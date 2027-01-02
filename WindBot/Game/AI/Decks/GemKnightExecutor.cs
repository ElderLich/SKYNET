using System;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game.AI.Decks
{
    [Deck("GemKnight", "AI_GemKnight")]
    public class GemKnightExecutor : FiendsmithRouteExecutor
    {
        public static class CardId
        {
            // Monsters
            public const int Armadillo = 27004302; // Gem-Armadillo
            public const int Garnet = 91731841; // Gem-Knight Garnet
            public const int AshBlossomJoyousSpring = 14558127; // Ash Blossom & Joyous Spring
            public const int Hollow = 88225269; // Gem-Knight Hollowcore
            public const int Nepyrim = 51831560; // Gem-Knight Nepyrim
            public const int Quartz = 35622739; // Gem-Knight Quartz
            public const int Lurrie = 97651498; // Fabled Lurrie
            public const int Crystal = 79531196; // Crystal Rose
            public const int Lazuli = 81846636; // Gem-Knight Lazuli
            public const int LacrimaTheCrimsonTears = 28803166; // Lacrima the Crimson Tears
            public const int FiendsmithEngraver = 60764609; // Fiendsmith Engraver
            public const int EffectVeiler = 97268402; // Effect Veiler
            public const int MaxxC = 23434538; // Maxx "C"

            // Spell Cards
            public const int CalledByTheGrave = 24224830; // Called by the Grave
            public const int Fusion = 1264319; // Gem-Knight Fusion
            public const int Dispersion = 24220368; // Gem-Knight Dispersion
            public const int Tract = 98567237; // Fiendsmith's Tract
            public const int Brilliant = 7394770; // Brilliant Fusion
            public const int HarpiesFeatherDuster = 18144506; // Harpie's Feather Duster
            public const int Raigeki = 12580477; // Raigeki

            // Trap Cards
            public const int InfiniteImpermanence = 10045474; // Infinite Impermanence

            // Extra Deck
            public const int Phantom = 24484270; // Gem-Knight Phantom Quartz
            public const int Masquerena = 65741786; // I:P Masquerena
            public const int Seraphinite = 3113836; // Gem-Knight Seraphinite
            public const int Rose = 55610199; // Gem-Knight Lady Rose Diamond
            public const int Shadow = 4731783; // A Bao A Qu, the Lightless Shadow
            public const int Zirconia = 8692301; // Gem-Knight Zirconia
            public const int LittleKnight = 29301450; // S:P Little Knight
            public const int Master = 39512984; // Gem-Knight Master Diamond
            public const int Sprind = 72329844; // Spright Sprind
            public const int MoonOfTheClosedHeaven = 71818935; // Moon of the Closed Heaven
            public const int FiendsmithsRequiem = 2463794; // Fiendsmith's Requiem
            public const int FiendsmithsSequence = 49867899; // Fiendsmith's Sequence
            public const int FiendsmithsLacrima = 46640168; // Fiendsmith's Lacrima
            public const int DDDWaveHighKingCaesar = 79559912; // D/D/D Wave High King Caesar

            // Other card references
            public const int Kristya = 59509952; // Archlord Kristya
            public const int FossilDyna = 42009836; // Fossil Dyna Pachycephalo
            public const int VanitysFiend = 47084486; // Vanity's Fiend
            public const int VanitysEmptiness = 5851097; // Vanity's Emptiness
            public const int EndOfAnubis = 65403020; // The End of Anubis
            public const int Kycoo = 88240808; // Kycoo the Ghost Destroyer
            public const int ChaosHunter = 97940434; // Chaos Hunter
            public const int Necrovalley = 47355498; // Necrovalley
            public const int SoulDrain = 73599290; // Soul Drain
            public const int Mudora = 99937011; // Mudora the Sword Oracle
            public const int Keldo = 63542003; // Keldo the Sacred Protector
            public const int DeepForest = 19954877; // Deep Forest of the Winter Raven
            public const int SpellCanceller = 84636823; // Spell Canceller
            public const int SecretVillage = 68462976; // Secret Village of the Spellcasters
            public const int IllusionOfTheWinterRavenWitch = 31321471; // Illusion of the Winter Raven Witch
            public const int MindMirrorForce = 66247039; // Mind Mirror Force
        }

        private bool _dispersionSearch, _failedSearch, _requiemSummoned;
        private ClientCard _mirrorDispersion, _impermFusion;
        private int _mirrorPairFusion;
        private bool _mirrorSpellNegated, _mirrorRedrawNegated, _mirrorSearchNegated, _crimsonDispersionNegated;
        private ClientCard _mirrorMasterMaterial;
        private int _mirrorDeckPicks;
        private ClientCard _mirrorShadow, _mirrorDiscard, _mirrorTarget;
        private ChainInfo _quartzRevival, _forestLink;
        private ChainInfo _fusion, _zirconia, _recycledMaster, _mirrorMaster, _returnedNepyrim;
        private int _firstMaterial;
        private readonly List<ClientCard> _diamondSelected = new List<ClientCard>();

        private static readonly int[] CrystalFuel =
        {
            Lacrima, CardId.Zirconia, CardId.Seraphinite, CardId.Master, CardId.Rose
        };

        // This last resort follows all offered emergency sets. Keep Lady
        // for a later revival instead of spending her as the only cost.
        private bool EmergencyCrystal()
        {
            if (Card.Location != CardLocation.Grave || !EmergencyBlock() || !Ready() || Card.IsDisabled() ||
                Duel.Player != 0 || Duel.MainPhase == null || !Duel.MainPhase.ActivableCards.Contains(Card) ||
                Duel.CurrentChain.Count != 0 || AI.SelectingEffectYn || _lifetime.IsCancellationRequested ||
                Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2 ||
                Index(CardId.Crystal, ActivateDescription) != 0 || _uses.Contains(CardId.Crystal * 16 + 1))
                return false;
            if (Enemy.GetFaceupMonsters().Any(c => !c.IsDisabled() &&
                c.IsCode(CardId.FossilDyna, CardId.VanitysFiend, CardId.Kristya, CardId.EndOfAnubis, CardId.Kycoo, CardId.ChaosHunter)) ||
                Enemy.GetSpells().Concat(Bot.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                c.IsCode(CardId.Necrovalley, CardId.SoulDrain, CardId.VanitysEmptiness))) return false;
            Table now = ReadTable();
            return !now.NoBanish && now.Space > 0 && Bot.Graveyard.Contains(Card) &&
                CrystalFuel.Any(id => id != CardId.Rose && now.Grave.Contains(id)) && Payment(CardId.Crystal);
        }

        private bool EmergencyBlock()
        {
            // Use an offered set only after the engine has declined stronger plays.
            if (Bot.GetMonsterCount() != 0 || Bot.LifePoints <= 0 || Card.Level > 4)
                return false;
            return Enemy.GetFaceupMonsters().Where(c => c.IsAttack())
                .Sum(c => Math.Max(0, c.Attack)) >= Bot.LifePoints;
        }

        public GemKnightExecutor(GameAI ai, Duel duel)
            : base(ai, duel)
        {
            int ash = Executors.IndexOf(Executors.First(e => e.CardId == CardId.AshBlossomJoyousSpring));
            Executors.Insert(ash, new CardExecutor(ExecutorType.Activate, CardId.Shadow, StopDeepForest));
            AddExecutor(ExecutorType.Activate, CardId.HarpiesFeatherDuster, ClearRestriction);
            // Negating a board clear must compete before the quick Links.
            // Destroying a normal spell or making S:P does not stop it.
            AddExecutor(ExecutorType.Activate, CardId.Hollow, () =>
                Card.Location == CardLocation.Grave && BoardAtRisk() && HollowEffect());
            AddExecutor(ExecutorType.Activate, CardId.Masquerena, MasquerenaEffect);
            AddExecutor(ExecutorType.Activate, CardId.LittleKnight, LittleKnightEffect);
            AddExecutor(ExecutorType.Activate, CardId.Shadow, ShadowEffect);
            if (AI.Game != null && AI.Game.Connection != null) AI.Game.Connection.Disconnected += Disconnect;
            AddExecutor(ExecutorType.GoToEndPhase, () =>
            {
                Decide();
                return _stop && !Duel.MainPhase.CanBattlePhase && !Hand(CardId.CalledByTheGrave) && !Hand(CardId.InfiniteImpermanence);
            });
            AddExecutor(ExecutorType.Activate, CardId.Dispersion, DispersionBeforeMirror);
            AddExecutor(ExecutorType.Summon, SummonBeforeMirror);
            AddExecutor(ExecutorType.Activate, CardId.Fusion, FusionBeforeMirror);
            AddExecutor(ExecutorType.Activate, Engraver, EngraverBeforeMirror);
            foreach (int id in SmithNormals)
                AddExecutor(ExecutorType.Summon, id, SmithAfterImperm);
            AddExecutor(ExecutorType.SpSummon, Moon, SmithAfterImperm);
            AddExecutor(ExecutorType.SpSummon, Requiem, SmithAfterImperm);
            AddExecutor(ExecutorType.GoToBattlePhase, () => { Decide(); return _stop; });
            AddExecutor(ExecutorType.SpellSet, () => _stop && Card.IsCode(CardId.CalledByTheGrave, CardId.InfiniteImpermanence));
            AddExecutor(ExecutorType.SpSummon, Moon, MoonBeforePhantom);
            AddExecutor(ExecutorType.Activate, TryPlan);
            AddExecutor(ExecutorType.Summon, TryPlan);
            AddExecutor(ExecutorType.SpSummon, TryPlan);
            AddExecutor(ExecutorType.Activate, CardId.Tract, () => Card.Location != CardLocation.Grave
                && Ready() && (Searchable(CardId.Lurrie) || Hand(CardId.Lurrie) && (Searchable(Crimson) || Searchable(Engraver))));
            AddExecutor(ExecutorType.Activate, CardId.Lurrie, () => Ready() && Card.Location == CardLocation.Grave);
            AddExecutor(ExecutorType.SpSummon, Requiem, () => Live(Crimson) && Spend(CardId.Lurrie));
            AddExecutor(ExecutorType.Activate, Engraver, EngraverExtension);
            AddExecutor(ExecutorType.SpSummon, Sequence, () => !Field(Sequence) && Field(Engraver) &&
                (Field(CardId.Nepyrim) && Spend(Engraver, CardId.Seraphinite) || Spend(Engraver, Crimson)));
            AddExecutor(ExecutorType.SpSummon, CardId.Sprind, () => !_gemOnly && Bot.HasInDeck(CardId.Crystal) && SmithStart()
                && Spend(Sequence, Lacrima));
            AddExecutor(ExecutorType.Activate, CardId.Sprind, SprindEffect);
            AddExecutor(ExecutorType.Activate, CardId.Crystal, () => Ready() && (Card.Location == CardLocation.Grave
                ? Grave(Lacrima) && Payment(CardId.Crystal) : Bot.HasInDeck(CardId.Nepyrim, CardId.Hollow)));
            AddExecutor(ExecutorType.Activate, CardId.Hollow, HollowEffect);
            AddExecutor(ExecutorType.Activate, CardId.Master, CopySeraphinite);
            AddExecutor(ExecutorType.Activate, CardId.Rose, () => Duel.Player == 0 && Ready() && Respond() && EnemyBoard() && Payment(CardId.Rose));
            AddExecutor(ExecutorType.Activate, CardId.Armadillo, () => Ready() && DefaultCheckWhetherBotCanSearch());
            AddExecutor(ExecutorType.Activate, CardId.Nepyrim, NepyrimEffect);
            AddExecutor(ExecutorType.Activate, CardId.Quartz, QuartzEffect);
            AddExecutor(ExecutorType.Activate, CardId.Lazuli, () => Ready() && Grave(CardId.Garnet));
            AddExecutor(ExecutorType.Summon, CardId.Armadillo);
            AddExecutor(ExecutorType.Summon, CardId.Nepyrim, () => !Field(CardId.Brilliant) || !Field(CardId.Rose) || Field(Caesar));
            AddExecutor(ExecutorType.Summon, CardId.Quartz, () => Field(CardId.Nepyrim) && Field(CardId.Phantom) && Field(CardId.Seraphinite));
            AddExecutor(ExecutorType.SpSummon, CardId.Phantom, MakePhantom);
            AddExecutor(ExecutorType.Activate, CardId.Phantom, PhantomEffect);
            AddExecutor(ExecutorType.Activate, CardId.Dispersion, DispersionEffect);
            AddExecutor(ExecutorType.Activate, CardId.Brilliant, () => Ready() && (Card.IsFacedown() || Card.Location == CardLocation.Hand
                || (Hand(CardId.Fusion) && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1 && !Field(CardId.Shadow))));
            AddExecutor(ExecutorType.SpSummon, Moon, () => Field(CardId.Phantom) && Live(Crimson) && !Field(Moon) && !Field(CardId.Sprind)
                && (Spend(CardId.Armadillo, CardId.Nepyrim) || Spend(CardId.Armadillo, CardId.Lazuli) || Spend(CardId.Armadillo, CardId.Seraphinite)
                    || Spend(CardId.Quartz, CardId.Nepyrim)));
            AddExecutor(ExecutorType.SpSummon, CardId.Masquerena, MakeMasquerena);
            AddExecutor(ExecutorType.SpSummon, CardId.Shadow, () => Field(CardId.Rose) && (Field(Caesar) && Spend(Sequence, CardId.Phantom)
                || Field(CardId.Sprind) && (Spend(CardId.Phantom, Crimson, CardId.Crystal) ||
                    Spend(CardId.Phantom, Crimson, CardId.Nepyrim) || Spend(CardId.Phantom, Engraver, CardId.Crystal))));
            AddFiendsmithRoutes(CardId.Seraphinite, CardId.Nepyrim, CardId.Armadillo);
            AddExecutor(ExecutorType.Activate, CardId.Fusion, FusionEffect);
            AddExecutor(ExecutorType.Summon, CardId.Crystal, () => Bot.Hand.Count >= 2 && Bot.HasInDeck(CardId.Nepyrim)
                && !_uses.Contains(CardId.Nepyrim * 16 + 2));
            AddExecutor(ExecutorType.Summon, CardId.Lurrie, () => !_gemOnly && Bot.HasInExtra(Requiem) && Live(Crimson));
            AddExecutor(ExecutorType.Summon, CardId.Garnet);
            AddExecutor(ExecutorType.Activate, CardId.Fusion, RestoreLady);
            AddExecutor(ExecutorType.SpSummon, CardId.Shadow, FinishShadow);
            AddExecutor(ExecutorType.SpSummon, CardId.Shadow, () => ShadowAfterSequence(true) &&
                Spend(Sequence, CardId.Phantom));
            AddExecutor(ExecutorType.SpSummon, Moon, ClearPhantomBlocker);
            AddExecutor(ExecutorType.SpSummon, CardId.LittleKnight, ClearPhantomBlocker);
            AddExecutor(ExecutorType.MonsterSet, CardId.Lazuli, EmergencyBlock);
            AddExecutor(ExecutorType.MonsterSet, EmergencyBlock);
            AddExecutor(ExecutorType.Activate, CardId.Crystal, EmergencyCrystal);
            FinishRoutes();
            AddExecutor(ExecutorType.Activate, CardId.Fusion, RecoverForShadow);
        }

        public override void OnNewTurn()
        {
            base.OnNewTurn();
            _dispersionSearch = _failedSearch = _dispersionFusion = _gemOnly = _normalUsed = _serSpent = false;
            _responding = _stop = _allNoDirect = _requiemSummoned = false;
            _menu = null;
            _chosen = _committed = null;
            _quartz = _copy = _sentForCopy = null;
            _mirrorDispersion = _impermFusion = null;
            _mirrorPairFusion = 0;
            _mirrorSpellNegated = _mirrorRedrawNegated = _mirrorSearchNegated = _crimsonDispersionNegated = false;
            _mirrorMasterMaterial = null;
            _mirrorDeckPicks = 0;
            _mirrorShadow = _mirrorDiscard = _mirrorTarget = null;
            _forestLink = _quartzRevival = _zirconia = _recycledMaster = _mirrorMaster = _returnedNepyrim = null;
            _summons = _pending = _targetStage = _mode = 0;
            _uses.Clear();
            _diamondSelected.Clear();
            _noDirect.Clear();
        }

        public override void OnChainEnd()
        {
            _forestLink = _quartzRevival = _fusion = _zirconia = _recycledMaster = _mirrorMaster = _returnedNepyrim = null;
            _diamondSelected.Clear();
            _firstMaterial = 0;
            _quartz = _sentForCopy = null;
            // A negated activation can skip OnChainSolved. The host still
            // identifies the negated link before it clears the chain.
            if (Duel.Player == 0)
            {
                foreach (var link in Duel.CurrentChainInfo.Where((c, i) => c.ActivatePlayer == 0 &&
                    Duel.NegatedChainIndexList.Contains(i + 1)))
                {
                    if (Duel.Phase == DuelPhase.Standby && link.ActivateLocation == CardLocation.MonsterZone &&
                        link.IsActivateCode(CardId.Shadow) && link.ActivateDescription == Util.GetStringId(CardId.Shadow, 1))
                        _mirrorRedrawNegated = true;
                    if (Duel.Phase == DuelPhase.Main1 && link.ActivateLocation == CardLocation.SpellZone &&
                        (link.IsActivateCode(CardId.HarpiesFeatherDuster) || _mirrorDispersion != null &&
                        link.IsActivateCode(CardId.Dispersion) && link.RelatedCard == _mirrorDispersion))
                    {
                        _mirrorSpellNegated = true;
                        if (link.IsActivateCode(CardId.Dispersion) && _mode == 2)
                            _mirrorSearchNegated = true;
                    }
                    if (Duel.Phase == DuelPhase.Main1 && link.ActivateLocation == CardLocation.SpellZone &&
                        link.IsActivateCode(CardId.Dispersion) && link.ActivateDescription == Util.GetStringId(CardId.Dispersion, 0) &&
                        link == Duel.CurrentChainInfo[0] && CrimsonAfterIllusion())
                        _crimsonDispersionNegated = true;
                }
            }
            _mirrorDispersion = _impermFusion = null;
            _mirrorPairFusion = 0;
            _mirrorMasterMaterial = null;
            _mirrorDeckPicks = 0;
            _mirrorShadow = _mirrorDiscard = _mirrorTarget = null;
            _announcedZones = 0;
            _zoneLinks.Clear();
            _mode = _pending = _targetStage = 0;
            base.OnChainEnd();
        }

        public override int OnSelectPlace(int cardId, int player, CardLocation location, int available)
        {
            // The column remains negated through Main Phase 2, even after
            // the chain and the planned spell have both been cleared.
            if (player == 0 && location == CardLocation.SpellZone && infiniteImpermanenceNegatedColumns.Count != 0)
            {
                int safe = available;
                foreach (int column in infiniteImpermanenceNegatedColumns) safe &= ~(1 << column);
                if (safe != 0 && safe != available) return safe;
            }
            if (player == 0 && location == CardLocation.MonsterZone)
            {
                var phantom = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Phantom, CardId.Sprind));
                if (phantom != null)
                {
                    int linked = phantom.GetLinkedZones() & Zones.MainMonsterZones;
                    int free = available & Zones.MainMonsterZones;
                    int preferred = (cardId == CardId.Armadillo && !Field(CardId.Sprind)) || cardId == CardId.Nepyrim || cardId == Engraver
                        ? free & linked : free & ~linked;
                    if (preferred != 0) return preferred;
                }
            }
            return base.OnSelectPlace(cardId, player, location, available);
        }

        // Each candidate is one main-phase command. The rest of its path is
        // evaluated on private copies, never handed to GameAI as a queue.
        private sealed class Move
        {
            public int Id, Offset, Add, Cost, Monster, Mode, Discard;
            public int[] Pair = new int[0];
            public CardLocation Location;
            public ExecutorType Kind;

            public Move(int id, CardLocation from, int offset = 0)
            {
                Id = id;
                Location = from;
                Offset = offset;
                Kind = ExecutorType.Activate;
            }

            public Move(int id, params int[] pair)
            {
                Id = id;
                Pair = pair;
                Location = pair.Length > 0 ? CardLocation.Extra : CardLocation.Hand;
                Kind = pair.Length > 0 ? ExecutorType.SpSummon : ExecutorType.Summon;
            }

            public bool Match(ClientCard c)
            {
                return c != null && c.Controller == 0 && c.Id == Id && c.Location == Location;
            }
        }

        // Freeze the idle menu once. Search does not retain ClientCard,
        // selectors, MainPhase or Duel references.
        private sealed class Offers
        {
            private readonly HashSet<string> _entries = new HashSet<string>();
            public readonly bool HandTract;

            private static string Key(ExecutorType kind, int id, CardLocation from, int index)
            {
                return (int)kind + "/" + id + "/" + (int)from + "/" + index;
            }

            public Offers(MainPhase live)
            {
                foreach (ClientCard card in live.SummonableCards.Where(c => c != null && c.Controller == 0))
                    _entries.Add(Key(ExecutorType.Summon, card.Id, card.Location, 0));
                foreach (ClientCard card in live.SpecialSummonableCards.Where(c => c != null && c.Controller == 0))
                    _entries.Add(Key(ExecutorType.SpSummon, card.Id, card.Location, 0));
                for (int i = 0; i < live.ActivableCards.Count && i < live.ActivableDescs.Count; i++)
                {
                    var c = live.ActivableCards[i];
                    if (c == null || c.Controller != 0 || c.IsDisabled()) continue;
                    if (c.Id == CardId.Tract && c.Location == CardLocation.Hand &&
                        live.ActivableDescs[i] == CardId.Tract * 16) HandTract = true;
                    int offset = Index(c.Id, live.ActivableDescs[i]);
                    if (offset >= 0) _entries.Add(Key(ExecutorType.Activate, c.Id, c.Location, offset));
                }
            }

            public bool Accepts(Move a)
            {
                return _entries.Contains(Key(a.Kind, a.Id, a.Location, a.Offset));
            }
        }

        // Field stats are the ones this client currently sees. Mistaken
        // printed names (notably a copied Crystal Rose) must not supply
        // materials in a prediction. A real summon still requires its offer.
        private sealed class Body
        {
            public int Id, Name, Type, Race, Level, Attribute, Slot, Attack;
            public bool Disabled, CanAttack;

            public Body(ClientCard card, bool direct)
            {
                Id = card.Id;
                Name = card.CurrentCode;
                Type = card.Type;
                Race = card.Race;
                Level = card.Level;
                Attribute = card.Attribute;
                Slot = card.Sequence;
                Attack = card.GetAttackPower();
                Disabled = card.IsDisabled();
                CanAttack = direct && card.IsAttack() && !card.Attacked && card.IsFaceup() && card.Attack > 0;
            }

            public bool Has(CardType type) { return (Type & (int)type) != 0; }
        }

        private sealed class Table
        {
            public List<int> Hand = new List<int>(), Field = new List<int>(), Grave = new List<int>(),
                Deck = new List<int>(), Extra = new List<int>(), Removed = new List<int>();
            public HashSet<int> Used = new HashSet<int>();
            public List<Body> Original = new List<Body>();
            public int[] Slots = new int[7], Arrows = new int[7];
            public int Sealed, RivalLinks, ExtraMask;

            public int Zone(bool link, bool preferred, params int[] materials)
            {
                int occupied = Sealed, linked = RivalLinks;
                int spent = 0;
                foreach (int id in materials)
                {
                    int slot = Array.IndexOf(Slots, id);
                    if (slot < 0 || (spent & (1 << slot)) != 0) return -1;
                    spent |= 1 << slot;
                }
                for (int i = 0; i < 7; i++)
                {
                    if (Slots[i] == 0 || (spent & (1 << i)) != 0) continue;
                    occupied |= 1 << i;
                    linked |= Arrows[i];
                }
                if (link && (occupied & (Zones.z5 | Zones.z6)) == 0)
                {
                    if ((ExtraMask & Zones.z5) != 0) return 5;
                    if ((ExtraMask & Zones.z6) != 0) return 6;
                }
                int free = Zones.MainMonsterZones & ~occupied;
                if (link) free &= linked;
                int choices = preferred ? free & linked : free & ~linked;
                if (choices == 0) choices = free;
                for (int i = 0; i < 5; i++)
                    if ((choices & (1 << i)) != 0) return i;
                return -1;
            }

            public void Release(int id)
            {
                int slot = Array.IndexOf(Slots, id);
                if (slot < 0) return;
                Slots[slot] = Arrows[slot] = 0;
                if (slot < 5) Space++;
            }

            public bool Active(int id)
            {
                return Field.Count(x => x == id) > Original.Count(c => c.Id == id && c.Disabled);
            }

            public bool EffectBody(int id)
            {
                return Field.Count(x => x == id) > Original.Count(c => c.Id == id && !c.Has(CardType.Effect));
            }
            public bool Search, GemOnly, Redirect, RedirectSpells, NoBanish, DeckLock, Tax, Copied, SetBrilliant;
            public int Normals, Space, FreeSpells, LP, Summons, EnemyCount, EnemyHand, Exposure, Depth, Value, Risk;
            public int EnemyLife, Wall, DiamondPower;
            public bool Battle;
            public bool SerSpent, DispFusion, DispSearch, FailedSearch, Protected, RequiemSummoned;
            public Move First;
            public string Expected;

            public Table Copy()
            {
                var t = (Table)MemberwiseClone();
                t.Slots = (int[])Slots.Clone();
                t.Arrows = (int[])Arrows.Clone();
                t.Hand = new List<int>(Hand);
                t.Field = new List<int>(Field);
                t.Grave = new List<int>(Grave);
                t.Deck = new List<int>(Deck);
                t.Extra = new List<int>(Extra);
                t.Removed = new List<int>(Removed);
                t.Used = new HashSet<int>(Used);
                return t;
            }

            public bool Open(int id, int offset = 0) { return !Used.Contains(id * 16 + offset); }
            public bool CanNormal { get { return Space > 0 && (Normals > 0 || !SerSpent && Active(CardId.Seraphinite)); } }
            public bool CanLink { get { return !GemOnly && Extra.Contains(Requiem); } }
            public bool Shield
            {
                get
                {
                    return Open(CardId.Hollow, 1) && !NoBanish && Grave.Contains(CardId.Hollow) &&
                        Grave.Count(Knight) >= 3 && Field.Any(FusionBody);
                }
            }

            public static string Names(List<int> ids)
            {
                return string.Join(",", ids.OrderBy(x => x));
            }

            public string Visible()
            {
                return Names(Hand) + "/" + Names(Field) + "/" + Names(Grave) + "/" + Names(Removed) +
                    "/" + LP + "/" + GemOnly + "/" + DispFusion + "/" + DispSearch + "/" + FailedSearch + "/" + SetBrilliant;
            }

            public string Key()
            {
                return Visible() + "/" + Names(Deck) + "/" + Names(Extra) + "/" + Names(Used.ToList()) +
                    "/" + Normals + "/" + SerSpent + "/" + Copied + "/" + Space + "/" + FreeSpells + "/" +
                    string.Join(",", Slots) + "/" + string.Join(",", Arrows) + "/" + Summons + "/" + Protected;
            }
        }

        private sealed class Budget
        {
            public const int Milliseconds = 65, MaxNodes = 720;
            public readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
            public CancellationToken Token;
            public int Nodes;
            public bool Expired { get { return Token.IsCancellationRequested || Clock.ElapsedMilliseconds >= Milliseconds; } }
            public bool Full { get { return Nodes >= MaxNodes || Expired; } }
        }

        private static readonly SemaphoreSlim Capacity = new SemaphoreSlim(2, 2);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly HashSet<int> _uses = new HashSet<int>();
        private readonly HashSet<ClientCard> _noDirect = new HashSet<ClientCard>();
        private bool _gemOnly, _dispersionFusion, _normalUsed, _serSpent, _responding, _stop, _allNoDirect;
        private int _summons, _mode;
        private Table _chosen, _committed;
        private MainPhase _menu;
        private ClientCard _copy, _sentForCopy;
        private static readonly int[] Engine =
        {
            CardId.Armadillo, CardId.Hollow, CardId.Garnet, CardId.Nepyrim, CardId.Quartz, CardId.Crystal,
            CardId.Lazuli, CardId.Fusion, CardId.Dispersion, CardId.Brilliant, CardId.Tract, CardId.Lurrie, Crimson, Engraver
        };

        private static int Index(int id, int desc)
        {
            return desc <= 0 ? 0 : desc >= id * 16 && desc < id * 16 + 16 ? desc - id * 16 : -1;
        }

        private static bool FusionBody(int id)
        {
            return id == CardId.Rose || id == CardId.Seraphinite || id == CardId.Master || id == CardId.Zirconia;
        }

        private static bool Knight(int id)
        {
            return id == CardId.Hollow || id == CardId.Quartz || id == CardId.Garnet || id == CardId.Nepyrim ||
                id == CardId.Lazuli || id == CardId.Phantom || id == CardId.Dispersion || id == CardId.Fusion || FusionBody(id);
        }

        private int BattleWall()
        {
            return Enemy.GetFaceupMonsters().Where(c => !c.IsMonsterDangerous() && !c.IsMonsterInvincible() &&
                c.EquipCards.Count == 0).Select(c => c.GetDefensePower()).DefaultIfEmpty().Max();
        }

        // Droll stops both players from drawing even if Maxx "C" or
        // Fuwalos resolved earlier. A failed search alone does not.
        private bool DrawTax(bool includeFuwalos)
        {
            return DefaultCheckWhetherEnemyCanDraw() && (enemyResolvedEffectIdList.Contains(_CardId.MaxxC) ||
                includeFuwalos && enemyResolvedEffectIdList.Contains(_CardId.MulcharmyFuwalos));
        }

        private Table ReadTable()
        {
            int sealedZones = 0;
            foreach (var lockSource in _sealed)
                if (Enemy.MonsterZone.Contains(lockSource.Key) && lockSource.Key.IsFaceup()) sealedZones |= lockSource.Value;
            var t = new Table
            {
                Used = new HashSet<int>(_uses), Summons = _summons, RequiemSummoned = _requiemSummoned, LP = Bot.LifePoints,
                Search = DefaultCheckWhetherBotCanSearch(), GemOnly = _gemOnly,
                DispFusion = _dispersionFusion, DispSearch = _dispersionSearch, FailedSearch = _failedSearch,
                Normals = _normalUsed ? 0 : 1, SerSpent = _serSpent,
                NoBanish = resolvedEffectIdList.Contains(_CardId.ArtifactLancea) ||
                    Bot.HasInSpellZone(_CardId.ImperialIronWall, true, true) ||
                    Enemy.HasInSpellZone(_CardId.ImperialIronWall, true, true),
                Redirect = DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone),
                RedirectSpells = DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.SpellZone),
                DeckLock = Enemy.HasInSpellZone(_CardId.DeckLockdown, true, true),
                Tax = DrawTax(includeFuwalos: false),
                EnemyCount = Enemy.GetMonsterCount(), EnemyHand = Enemy.Hand.Count,
                Battle = Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase != null &&
                    Duel.MainPhase.CanBattlePhase && !_allNoDirect && !DefaultCheckWhetherCardIdIsNegated(CardId.Master),
                EnemyLife = Enemy.LifePoints,
                Wall = BattleWall(),
                Space = Enumerable.Range(0, 5).Count(i => Bot.MonsterZone[i] == null && (sealedZones & (1 << i)) == 0),
                FreeSpells = Enumerable.Range(0, 5).Count(i => Bot.SpellZone[i] == null && (sealedZones & (256 << i)) == 0),
                SetBrilliant = Bot.GetSpells().Any(c => c.IsFacedown() && c.Id == CardId.Brilliant)
            };
            // An extra normal summon performed by Nepyrim can arrive
            // outside the resolving chain. Reconcile the accounting with
            // the next menu rather than losing Seraphinite's live normal.
            if (t.Normals == 0 && t.SerSpent && Duel.MainPhase != null &&
                Duel.MainPhase.SummonableCards.Any(c => c.Controller == 0 && c.Location == CardLocation.Hand && c.Level <= 4))
                t.SerSpent = false;
            t.Hand.AddRange(Bot.Hand.Select(c => c.Id));
            t.Grave.AddRange(Bot.Graveyard.Select(c => c.Id));
            t.Removed.AddRange(Bot.Banished.Where(c => c.IsFaceup()).Select(c => c.Id));
            t.Extra.AddRange(Bot.ExtraDeck.Select(c => c.Id));
            t.Original.AddRange(Bot.GetFaceupMonsters().Select(c => new Body(c, DirectAllowed(c))));
            t.Field.AddRange(t.Original.Select(c => c.Id));
            t.Copied = _copy != null || t.Original.Any(c => c.Id == CardId.Crystal && Knight(c.Name));
            t.Sealed = sealedZones & Zones.MainMonsterZones;
            if (Enemy.MonsterZone[6] == null) t.ExtraMask |= Zones.z5;
            if (Enemy.MonsterZone[5] == null) t.ExtraMask |= Zones.z6;
            foreach (var card in Enemy.GetFaceupMonsters()) t.RivalLinks |= (card.GetLinkedZones() >> 16) & Zones.MainMonsterZones;
            foreach (var card in Bot.GetMonsters())
            {
                if (card.Sequence < 0 || card.Sequence >= 7) continue;
                t.Slots[card.Sequence] = card.IsFaceup() ? card.Id : -1;
                if (card.IsFaceup()) t.Arrows[card.Sequence] = card.GetLinkedZones();
            }
            foreach (int id in Engine) t.Deck.AddRange(Enumerable.Repeat(id, Math.Max(0, Bot.GetCardCountInDeck(id))));
            return t;
        }

        private static int SearchKnight(Table t)
        {
            if (t.Hand.Contains(CardId.Hollow) || t.Field.Contains(CardId.Hollow) || t.Grave.Contains(CardId.Fusion) ||
                !t.Open(CardId.Hollow) || t.Redirect || !t.Deck.Contains(CardId.Fusion) && t.Hand.Contains(CardId.Fusion))
                return t.Deck.Contains(CardId.Nepyrim) ? CardId.Nepyrim : CardId.Quartz;
            return t.Deck.Contains(CardId.Hollow) ? CardId.Hollow : CardId.Nepyrim;
        }

        private static int SearchSpell(Table t)
        {
            if (t.FailedSearch && !t.Grave.Contains(CardId.Fusion) && !t.Field.Contains(CardId.Phantom) &&
                !t.Hand.Contains(CardId.Hollow) && t.Open(CardId.Hollow) && t.Deck.Contains(CardId.Fusion) &&
                t.Deck.Contains(CardId.Hollow)) return CardId.Hollow;
            if (!t.Hand.Contains(CardId.Dispersion) && (!t.DispFusion || !t.DispSearch) && t.Deck.Contains(CardId.Dispersion))
                return CardId.Dispersion;
            return t.DispSearch && t.Field.Contains(CardId.Phantom) ? CardId.Quartz : CardId.Hollow;
        }

        private static bool Take(Table t, int id)
        {
            if (!t.Search || !t.Deck.Remove(id)) return false;
            t.Hand.Add(id);
            return true;
        }

        private static void Put(Table t, int id, bool special)
        {
            bool link = id == CardId.Phantom || id == Moon || id == Requiem;
            int slot = t.Zone(link, id == CardId.Nepyrim || id == CardId.Armadillo || id == Engraver);
            if (slot < 0)
            {
                t.Space = -1;
                return;
            }
            t.Slots[slot] = id;
            if (id == CardId.Phantom && slot >= 5) t.Arrows[slot] = slot == 5 ? 5 : 20;
            t.Field.Add(id);
            if (slot < 5) t.Space--;
            t.Summons++;
            if (special && t.Tax) t.Exposure += 170;
            if (t.Summons == 5 && t.EnemyHand > 0 && !t.Shield && !t.Protected) t.Exposure += 340;
            if (t.Shield) t.Protected = true;
        }

        private static void Summon(Table t, int id)
        {
            t.Hand.Remove(id);
            Put(t, id, false);
            if (id == CardId.Armadillo) Take(t, SearchKnight(t));
            if (id == CardId.Nepyrim && t.Open(id))
            {
                t.Used.Add(id * 16);
                Take(t, SearchSpell(t));
            }
            if (id == Crimson && t.Deck.Remove(Engraver))
                (t.Redirect ? t.Removed : t.Grave).Add(Engraver);
        }

        private static readonly int[] SendOrder =
        {
            CardId.Hollow, CardId.Garnet, CardId.Lazuli, CardId.Fusion, CardId.HarpiesFeatherDuster, CardId.Raigeki,
            CardId.EffectVeiler, CardId.AshBlossomJoyousSpring, CardId.InfiniteImpermanence, CardId.CalledByTheGrave
        };

        private static void ReviveNepyrim(Table t)
        {
            if (!t.Open(CardId.Nepyrim, 2) || t.Redirect || t.Space <= 0 || !t.Grave.Contains(CardId.Nepyrim)) return;
            int sent = SendOrder.FirstOrDefault(t.Hand.Contains);
            if (sent == 0) return;
            t.Used.Add(CardId.Nepyrim * 16 + 2);
            t.Hand.Remove(sent);
            t.Grave.Add(sent);
            t.Grave.Remove(CardId.Nepyrim);
            Put(t, CardId.Nepyrim, true);
            if (!t.Open(CardId.Nepyrim)) return;
            t.Used.Add(CardId.Nepyrim * 16);
            Take(t, SearchSpell(t));
        }


        private static bool GemMonster(int id)
        {
            return id == CardId.Armadillo || Knight(id) && id != CardId.Fusion && id != CardId.Dispersion;
        }

        // Master is a combat alternative. Do not spend a live Lady,
        // Phantom or the extra normal. Its continuous gain counts Gem
        // monsters still in the GY, including Armadillo but not spells.
        private static Move Diamond(Table t)
        {
            if (!t.Battle || t.FreeSpells == 0 || !t.Hand.Contains(CardId.Fusion) || !t.Extra.Contains(CardId.Master) ||
                t.EnemyCount > 0 && t.Wall < 2900) return null;
            var materials = new List<int>();
            foreach (int id in new[] { CardId.Garnet, CardId.Hollow, CardId.Lazuli, CardId.Quartz, CardId.Nepyrim })
            {
                materials.AddRange(t.Hand.Where(c => c == id));
                if (!t.Original.Any(c => c.Id == id && !Knight(c.Name))) materials.AddRange(t.Field.Where(c => c == id));
            }
            if (materials.Count < 3) return null;
            var three = materials.Take(3).ToArray();
            if (t.Space == 0 && three.All(id => t.Hand.Count(c => c == id) >= three.Count(c => c == id))) return null;
            int gems = t.Grave.Count(GemMonster) + (t.Redirect ? 0 : 3);
            // Do not bank on attack that could leave via a material trigger.
            if (!t.Redirect && three.Contains(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 2)) gems--;
            if (!t.Redirect && three.Contains(CardId.Quartz) && t.Open(CardId.Quartz, 1)) gems--;
            if (!t.Redirect && three.Contains(CardId.Lazuli) && (three.Contains(CardId.Garnet) || t.Grave.Contains(CardId.Garnet))) gems--;
            int power = 2900 + Math.Max(0, gems) * 100;
            int available = t.Original.Where(c => c.CanAttack && t.Field.Contains(c.Id)).Sum(c => c.Attack);
            if (t.EnemyCount == 0 ? power < t.EnemyLife || available >= power : power <= t.Wall) return null;
            return new Move(CardId.Fusion, CardLocation.Hand) { Monster = CardId.Master, Pair = three };
        }

        // Keep the material source with the action. Dispersion may use two
        // non-Rock Knights from the deck only while Fusion is in the grave.
        private static IEnumerable<Move> Lines(Table t)
        {
            if (t.Field.Contains(Requiem)) yield break;
            if (t.Field.Contains(Moon))
            {
                // In the protected variant Moon puts Nepyrim into the
                // grave first. A Phantom recycle can now keep Hollowcore.
                if (t.Hand.Contains(CardId.Fusion) && t.Space > 0 && t.Active(CardId.Phantom) &&
                    t.LP > 1000 && t.Open(CardId.Phantom, 1) &&
                    t.Extra.Contains(CardId.Rose) && t.Grave.Contains(CardId.Nepyrim) && t.Grave.Contains(CardId.Quartz))
                    yield return new Move(CardId.Phantom, CardLocation.MonsterZone, 1)
                    {
                        Monster = CardId.Rose, Pair = new[] { CardId.Nepyrim, CardId.Quartz }
                    };
                yield break;
            }
            Move diamond = Diamond(t);
            if (diamond != null) yield return diamond;
            bool phantom = t.Field.Contains(CardId.Phantom);
            bool nep = t.Field.Contains(CardId.Nepyrim);
            bool ser = t.Field.Contains(CardId.Seraphinite);
            bool arm = t.Field.Contains(CardId.Armadillo);
            bool hollow = t.Field.Contains(CardId.Hollow);
            bool rose = t.Field.Contains(CardId.Rose);
            bool deckFusion = t.Grave.Contains(CardId.Fusion);
            bool inHand = t.Hand.Contains(CardId.Dispersion) && t.FreeSpells > 0;
            bool readyHollow = t.Space > 0 && !t.Redirect && !hollow && t.Hand.Contains(CardId.Hollow) &&
                t.Open(CardId.Hollow) && (t.Deck.Contains(CardId.Garnet) || !t.RedirectSpells && t.Deck.Contains(CardId.Fusion));
            // An unopposed search for Armadillo adds a body, but here that
            // puts the fifth summon ahead of the first live negate. The
            // existing LIGHT body can bridge Hollowcore immediately.
            bool shieldFirst = t.EnemyHand > 0 && t.Active(CardId.Crystal) && nep && !t.DispFusion &&
                t.Summons <= 4 && !t.NoBanish && !t.Redirect && !t.RedirectSpells && t.Extra.Contains(CardId.Rose) &&
                (deckFusion || t.Deck.Contains(CardId.Fusion) && t.Open(CardId.Hollow)) &&
                (hollow || readyHollow || t.Deck.Contains(CardId.Hollow) && t.Search);
            bool spareNormal = arm && ser && rose && phantom && t.CanLink && t.Extra.Contains(Moon) &&
                !t.Field.Contains(CardId.Nepyrim) && t.Hand.Contains(CardId.Nepyrim);
            if (readyHollow)
            {
                int cost = !deckFusion && !t.RedirectSpells && t.Deck.Contains(CardId.Fusion) ? CardId.Fusion :
                    t.Deck.Contains(CardId.Garnet) ? CardId.Garnet : CardId.Fusion;
                if (t.Deck.Contains(cost) && (cost != CardId.Fusion || !t.RedirectSpells))
                    yield return new Move(CardId.Hollow, CardLocation.Hand) { Cost = cost };
            }
            if (!shieldFirst && t.Space > 0 && t.Active(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 1))
            {
                foreach (int id in new[] { CardId.Armadillo, CardId.Nepyrim, CardId.Quartz, CardId.Garnet })
                    if (t.Hand.Contains(id) && (id == CardId.Armadillo || arm || !inHand))
                        yield return new Move(CardId.Nepyrim, CardLocation.MonsterZone, 1) { Monster = id };
            }
            if (t.CanNormal)
            {
                foreach (int id in new[] { CardId.Armadillo, CardId.Nepyrim, CardId.Crystal, CardId.Quartz,
                    CardId.Lurrie, Crimson, CardId.Garnet })
                {
                    if (!t.Hand.Contains(id) || id == CardId.Nepyrim && spareNormal ||
                        id == CardId.Armadillo && shieldFirst) continue;
                    if (id == CardId.Garnet && (ser || phantom) &&
                        (t.Hand.Contains(CardId.Armadillo) || t.Hand.Contains(CardId.Nepyrim))) continue;
                    // Keep the ordinary summon available while Nepyrim can
                    // summon Armadillo immediately and still search.
                    if (id == CardId.Armadillo && nep && t.Open(CardId.Nepyrim, 1) &&
                        t.Search && t.Deck.Contains(CardId.Hollow) && !hollow && !arm) continue;
                    if ((id == CardId.Quartz || id == CardId.Garnet) && !nep && !hollow && !arm) continue;
                    if ((id == Crimson || id == CardId.Lurrie) && !t.CanLink) continue;
                    yield return new Move(id);
                }
            }
            if (t.Active(CardId.Crystal) && !t.Copied && !t.Redirect &&
                t.Deck.Contains(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 2))
                yield return new Move(CardId.Crystal, CardLocation.MonsterZone) { Monster = CardId.Nepyrim };
            if (inHand && !t.DispSearch)
            {
                foreach (int id in new[] { CardId.Armadillo, CardId.Hollow, CardId.Nepyrim, CardId.Quartz })
                {
                    if (shieldFirst && (readyHollow || hollow || id != CardId.Hollow)) continue;
                    if (id == CardId.Hollow && (!t.Open(CardId.Hollow) || readyHollow || hollow)) continue;
                    // With an available extra normal, Armadillo can obtain
                    // the very same Knight while leaving an effect body.
                    // Exclude the short route when it delays the shield.
                    if (!shieldFirst && t.Active(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 1) &&
                        !t.Copied && t.Search && t.Deck.Contains(CardId.Armadillo) && !arm && !t.Hand.Contains(CardId.Armadillo) &&
                        (t.Active(CardId.Phantom) && t.Deck.Contains(CardId.Nepyrim) ||
                         t.Space >= 2 && t.Open(CardId.Hollow) && t.Deck.Contains(CardId.Hollow)) &&
                        t.Space > 0 && id != CardId.Armadillo) continue;
                    if (t.Search && t.Deck.Contains(id) || t.Removed.Contains(id))
                        yield return new Move(CardId.Dispersion, CardLocation.Hand) { Mode = 2, Add = id };
                }
            }
            if (t.Space > 0 && t.Deck.Contains(CardId.Nepyrim))
            {
                if (t.Open(CardId.Brilliant) && (t.SetBrilliant || t.FreeSpells > 0 && t.Hand.Contains(CardId.Brilliant)) &&
                    t.Deck.Contains(CardId.Hollow) && t.Extra.Contains(CardId.Seraphinite))
                    yield return new Move(CardId.Brilliant, t.SetBrilliant ? CardLocation.SpellZone : CardLocation.Hand)
                    {
                        Monster = CardId.Seraphinite, Pair = new[] { CardId.Nepyrim, CardId.Hollow }
                    };
                if (inHand && !t.DispFusion && deckFusion && !t.Redirect && !(shieldFirst && hollow && !phantom))
                {
                    int result = ser || t.Copied ? CardId.Rose : CardId.Seraphinite;
                    if (t.Extra.Contains(result))
                    {
                        int preferred = t.DispSearch && !arm && !ser && !t.Copied ? CardId.Hollow : CardId.Quartz;
                        // Without a spare Gem, recycling the only Nepyrim
                        // before its GY trigger strands the intended revival.
                        int[] partners = preferred == CardId.Hollow && t.Deck.Contains(CardId.Hollow) &&
                            !t.Grave.Contains(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 2)
                            ? new[] { CardId.Hollow } : new[] { preferred, preferred == CardId.Hollow ? CardId.Quartz : CardId.Hollow };
                        foreach (int partner in partners)
                            if (t.Deck.Contains(partner) && !(arm && partner == CardId.Hollow && t.Grave.Contains(CardId.Hollow) &&
                                t.Deck.Contains(CardId.Quartz) && t.Open(CardId.Quartz, 1) && t.Grave.Contains(CardId.Nepyrim)))
                                yield return new Move(CardId.Dispersion, CardLocation.Hand)
                                {
                                    Mode = 1, Monster = result, Pair = new[] { CardId.Nepyrim, partner }
                                };
                    }
                }
            }
            if (t.Hand.Contains(CardId.Fusion) && t.FreeSpells > 0 && !deckFusion && !t.Redirect)
            {
                if (arm && t.Hand.Contains(CardId.Nepyrim) && t.Extra.Contains(CardId.Zirconia))
                    yield return new Move(CardId.Fusion, CardLocation.Hand)
                    {
                        Monster = CardId.Zirconia, Pair = new[] { CardId.Nepyrim, CardId.Armadillo }
                    };
                if (t.Hand.Contains(CardId.Nepyrim) && t.Hand.Contains(CardId.Quartz) &&
                    t.Extra.Contains(CardId.Seraphinite) && t.Space > 0)
                    yield return new Move(CardId.Fusion, CardLocation.Hand)
                    {
                        Monster = CardId.Seraphinite, Pair = new[] { CardId.Nepyrim, CardId.Quartz }
                    };
            }
            // After Dispersion, Zirconia can clear the blocker and the
            // revived Nepyrim can attack directly. Keep both when Phantom
            // cannot search or pay for a Fusion.
            bool keepPair = !t.Search && t.LP <= 1000 && t.Field.Count == 2 && nep && t.Field.Contains(CardId.Zirconia);
            if (!phantom && !keepPair && t.Extra.Contains(CardId.Phantom))
            {
                int[] options = { CardId.Hollow, CardId.Crystal, CardId.Nepyrim, CardId.Armadillo,
                    CardId.Quartz, CardId.Garnet, CardId.Zirconia };
                var bodies = options.Where(c => c != CardId.Crystal || t.Copied).Where(t.Field.Contains).ToList();
                for (int i = 0; i < bodies.Count; i++)
                    for (int j = i + 1; j < bodies.Count; j++)
                    {
                        // Armadillo is a Gem but not a Gem-Knight. Keep
                        // this effect body for Moon when two Knights can
                        // put both a DARK negate and a LIGHT Fairy in GY.
                        if (arm && nep && (readyHollow || hollow) && t.CanLink && (bodies[i] == CardId.Armadillo ||
                            bodies[j] == CardId.Armadillo)) continue;
                        if (t.Copied && hollow && nep && (bodies[i] == CardId.Crystal || bodies[j] == CardId.Crystal)) continue;
                        yield return new Move(CardId.Phantom, bodies[i], bodies[j]);
                    }
            }
            // Paying for Lady too early consumes the live Hollowcore
            // shield during the second search or occupies the linked zone
            // needed by a partner. Resolve the free normal/search first.
            bool waiting = ser && (inHand && t.Search && !t.DispSearch ||
                t.CanNormal && t.Hand.Contains(CardId.Nepyrim) ||
                nep && t.Open(CardId.Nepyrim, 1) && t.Hand.Contains(CardId.Armadillo) ||
                nep && t.Field.Contains(CardId.Quartz) && t.CanLink);
            if (!waiting && t.Active(CardId.Phantom) && t.LP > 1000 && t.Space > 0 &&
                t.Open(CardId.Phantom, 1) && !(inHand && !t.DispFusion && deckFusion))
            {
                // A second Seraphinite does not grant another normal.
                // Keep the linked space for Moon and let the first copy
                // pay for it. The recycler is still live after Caesar.
                int body = rose && ser && arm && t.CanLink && t.Extra.Contains(Moon)
                    ? 0 : rose ? CardId.Seraphinite : CardId.Rose;
                if (body == CardId.Rose && t.Extra.Contains(body) &&
                    (t.Grave.Contains(CardId.Quartz) || t.Removed.Contains(CardId.Quartz)) &&
                    (t.Grave.Contains(CardId.Hollow) || t.Removed.Contains(CardId.Hollow)))
                    yield return new Move(CardId.Phantom, CardLocation.MonsterZone, 1)
                    {
                        Monster = body, Pair = new[] { CardId.Quartz, CardId.Hollow }
                    };
                if (t.Extra.Contains(body) && (t.Grave.Contains(CardId.Nepyrim) || t.Removed.Contains(CardId.Nepyrim)))
                {
                    foreach (int id in new[] { CardId.Quartz, CardId.Hollow, CardId.Garnet, CardId.Lazuli })
                        if (t.Grave.Contains(id) || t.Removed.Contains(id))
                            yield return new Move(CardId.Phantom, CardLocation.MonsterZone, 1)
                            {
                                Monster = body, Pair = new[] { CardId.Nepyrim, id }
                            };
                }
            }
            if (t.EnemyCount > 0 && t.Open(CardId.Quartz) && !t.GemOnly && !t.SetBrilliant && t.FreeSpells > 0 &&
                !t.Hand.Contains(CardId.Brilliant) && t.Hand.Contains(CardId.Quartz) && t.Deck.Contains(CardId.Brilliant))
                yield return new Move(CardId.Quartz, CardLocation.Hand);
            bool lurrie = t.Hand.Contains(CardId.Lurrie) || t.Deck.Contains(CardId.Lurrie);
            bool crimson = t.Deck.Contains(Crimson) || t.Hand.Contains(Crimson);
            if ((!t.CanLink || !lurrie || !crimson || t.DeckLock) && t.Hand.Contains(CardId.Tract) &&
                t.Hand.Contains(CardId.Nepyrim) && t.Space > 0 && t.Open(CardId.Nepyrim, 2) &&
                t.Open(CardId.Tract) && t.Search && !t.Redirect && t.FreeSpells > 0)
            {
                int add = t.Deck.Contains(Engraver) ? Engraver : Crimson;
                if (t.Deck.Contains(add))
                    yield return new Move(CardId.Tract, CardLocation.Hand) { Add = add, Discard = CardId.Nepyrim };
            }
            if (!t.CanLink || t.Redirect || t.DeckLock || !crimson) yield break;
            if (t.Search && t.FreeSpells > 0 && !t.RedirectSpells && !t.Grave.Contains(CardId.Tract) &&
                !t.Field.Contains(CardId.Lurrie) && (t.Hand.Contains(CardId.Lurrie) || t.Deck.Contains(CardId.Lurrie)))
            {
                if (t.Hand.Contains(CardId.Tract) && t.Open(CardId.Tract))
                {
                    int add = t.Deck.Contains(CardId.Lurrie) ? CardId.Lurrie :
                        t.Deck.Count(id => id == Engraver) > 1 || !t.Deck.Contains(Crimson) ? Engraver : Crimson;
                    bool loadGrave = t.CanNormal && !t.Grave.Contains(Engraver) &&
                        t.Deck.Count(id => id == Engraver) <= (add == Engraver ? 1 : 0) &&
                        (t.Hand.Contains(Engraver) || add == Engraver);
                    if (t.Deck.Contains(add) && t.Space > 0)
                        yield return new Move(CardId.Tract, CardLocation.Hand)
                        {
                            Add = add, Discard = loadGrave ? Engraver : CardId.Lurrie
                        };
                }
                else if (t.Hand.Contains(Engraver) && t.Deck.Contains(CardId.Tract) && t.Open(Engraver))
                    yield return new Move(Engraver, CardLocation.Hand) { Add = CardId.Tract, Cost = Engraver };
            }
            foreach (int fiend in new[] { CardId.Lurrie, Crimson })
            {
                if (!t.Field.Contains(fiend) || fiend == Crimson && !t.Grave.Contains(Engraver)) continue;
                if (t.Original.Any(c => c.Id == fiend && ((c.Race & (int)CardRace.Fiend) == 0 ||
                    (c.Attribute & (int)CardAttribute.Light) == 0))) continue;
                yield return new Move(Requiem, fiend);
            }
            if (!t.Extra.Contains(Moon) || !phantom && !(ser && rose)) yield break;
            if (arm && nep && t.EffectBody(CardId.Armadillo) && t.EffectBody(CardId.Nepyrim))
                yield return new Move(Moon, CardId.Armadillo, CardId.Nepyrim);
            if (nep && t.Field.Contains(CardId.Quartz)) yield return new Move(Moon, CardId.Quartz, CardId.Nepyrim);
            if (arm && ser) yield return new Move(Moon, CardId.Armadillo, CardId.Seraphinite);
            if (!arm && nep && ser) yield return new Move(Moon, CardId.Seraphinite, CardId.Nepyrim);
            if (!arm && phantom && ser && rose) yield return new Move(Moon, CardId.Seraphinite, CardId.Phantom);
        }

        // Spend costs even on a failed effect. All other sends, shuffles and
        // trigger rewards belong exclusively to the success branch.
        private static Table Advance(Table p, Move a, bool negate)
        {
            var t = p.Copy();
            t.Depth++;
            if (t.First == null) t.First = a;
            if (a.Kind == ExecutorType.Summon)
            {
                if (t.Normals > 0) t.Normals--;
                else t.SerSpent = true;
                if (!negate) Summon(t, a.Id);
                else
                {
                    t.Hand.Remove(a.Id);
                    Put(t, a.Id, false);
                    if (a.Id == CardId.Nepyrim) t.Used.Add(a.Id * 16);
                }
                return t;
            }
            if (a.Kind == ExecutorType.SpSummon)
            {
                foreach (int id in a.Pair)
                {
                    t.Field.Remove(id);
                    (t.Redirect ? t.Removed : t.Grave).Add(id);
                    t.Release(id);
                }
                t.Extra.Remove(a.Id);
                if (negate)
                {
                    (t.Redirect ? t.Removed : t.Grave).Add(a.Id);
                    return t;
                }
                // Moon temporarily occupies a linked main zone. If the
                // field already supports Lady and a second normal, using
                // them first protects the continuation from later locks.
                if (a.Id == Moon && !p.Hand.Contains(CardId.Fusion) && p.Field.Contains(CardId.Phantom) && p.Open(CardId.Phantom, 1) &&
                    p.LP > 1000 && !p.Field.Contains(CardId.Rose) && p.Extra.Contains(CardId.Rose) &&
                    p.Grave.Contains(CardId.Quartz) && (p.Grave.Contains(CardId.Hollow) || p.Grave.Contains(CardId.Nepyrim)))
                    t.Exposure += 120;
                Put(t, a.Id, true);
                if (a.Id == CardId.Phantom)
                {
                    t.Used.Add(a.Id * 16);
                    Take(t, SearchSpell(t));
                }
                return t;
            }
            int source = a.Id;
            if (source != CardId.Fusion && source != CardId.Dispersion) t.Used.Add(source * 16 + a.Offset);
            if (source == CardId.Dispersion)
            {
                if (a.Mode == 1) t.DispFusion = true;
                else
                {
                    t.DispSearch = true;
                    t.FailedSearch = negate;
                }
            }
            if (source == CardId.Phantom) t.LP -= 1000;
            else if (source == CardId.Hollow)
            {
                t.Deck.Remove(a.Cost);
                t.Grave.Add(a.Cost);
            }
            else if (a.Location == CardLocation.Hand)
            {
                t.Hand.Remove(source);
                if (source == CardId.Brilliant && !negate) t.FreeSpells--;
                else if (source != CardId.Brilliant || negate)
                {
                    bool replaced = source == Engraver || source == CardId.Quartz ? t.Redirect : t.RedirectSpells;
                    (replaced ? t.Removed : t.Grave).Add(source);
                }
            }
            if (source == CardId.Brilliant) t.SetBrilliant = false;
            if (negate) return t;
            if (source == CardId.Hollow)
            {
                t.Hand.Remove(source);
                Put(t, source, true);
            }
            else if (source == CardId.Crystal)
            {
                t.Copied = true;
                t.Deck.Remove(a.Monster);
                t.Grave.Add(a.Monster);
                ReviveNepyrim(t);
            }
            else if (source == CardId.Nepyrim) Summon(t, a.Monster);
            else if (source == CardId.Quartz)
            {
                t.GemOnly = t.SetBrilliant = true;
                t.Deck.Remove(CardId.Brilliant);
                t.FreeSpells--;
            }
            else if (a.Add != 0)
            {
                if (source == CardId.Dispersion && t.Removed.Remove(a.Add)) t.Hand.Add(a.Add);
                else Take(t, a.Add);
                if (source == CardId.Tract && t.Hand.Remove(a.Discard))
                {
                    if (a.Discard == CardId.Lurrie) Put(t, CardId.Lurrie, true);
                    else
                    {
                        t.Grave.Add(a.Discard);
                        if (a.Discard == CardId.Nepyrim) ReviveNepyrim(t);
                    }
                }
            }
            else if (a.Pair.Length > 0)
            {
                bool recycle = source == CardId.Phantom;
                foreach (int id in a.Pair)
                {
                    if (recycle)
                    {
                        if (!t.Removed.Remove(id)) t.Grave.Remove(id);
                        t.Deck.Add(id);
                    }
                    else
                    {
                        if (source != CardId.Fusion) t.Deck.Remove(id);
                        else if (!t.Hand.Remove(id) && t.Field.Remove(id)) t.Release(id);
                        (t.Redirect ? t.Removed : t.Grave).Add(id);
                    }
                }
                t.Extra.Remove(a.Monster);
                Put(t, a.Monster, true);
                bool trigger = !recycle && t.Hand.Count > 0 && a.Pair.Contains(CardId.Nepyrim);
                if (!recycle && !t.Redirect && a.Pair.Contains(CardId.Quartz) && t.Open(CardId.Quartz, 1))
                {
                    int take = !t.DispSearch && !t.Field.Contains(CardId.Rose) && t.Grave.Contains(CardId.Hollow)
                        ? CardId.Hollow : CardId.Nepyrim;
                    if (t.Grave.Remove(take)) t.Hand.Add(take);
                    t.Used.Add(CardId.Quartz * 16 + 1);
                }
                if (trigger) ReviveNepyrim(t);
                if (a.Monster == CardId.Master)
                {
                    int gains = t.Grave.Count(GemMonster);
                    if (a.Pair.Contains(CardId.Lazuli) && t.Grave.Contains(CardId.Garnet)) gains--;
                    t.DiamondPower = 2900 + Math.Max(0, gains) * 100;
                }
            }
            return t;
        }


        private static int Grade(Table t)
        {
            if (t.Space < 0) return -100000;
            int v = t.Hand.Count * 28 + t.Field.Count * 65 - t.Exposure - t.Depth * 3;
            if (t.Normals > 0) v += 28;
            if (t.DiamondPower > 0 && t.Field.Contains(CardId.Master))
            {
                if (t.EnemyCount == 0 && t.DiamondPower >= t.EnemyLife) return 30000 - t.Depth;
                if (t.Wall >= 2900 && t.DiamondPower > t.Wall) v += 1220;
            }
            if (t.Active(CardId.Phantom) && t.Open(CardId.Phantom, 1) && t.LP > 1000 && t.Field.Contains(CardId.Rose)) v += 45;
            if (t.LP <= 1000) v -= 110;
            if (t.Field.Contains(CardId.Phantom)) v += 240;
            if (t.Field.Contains(CardId.Seraphinite)) v += t.SerSpent ? 85 : 130;
            if (t.Field.Contains(CardId.Rose)) v += 410;
            if (t.Shield) v += 330;
            if (t.Grave.Contains(CardId.Fusion)) v += 90;
            if (t.SetBrilliant) v += 150;
            if (t.Hand.Contains(CardId.Dispersion) && !t.DispFusion && t.Grave.Contains(CardId.Fusion)) v += 160;
            if (t.Field.Contains(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 1)) v += 70;
            if (t.Field.Contains(CardId.Hollow) && !t.Field.Contains(CardId.Phantom)) v += 75;
            // Do not score a future Caesar without the available targets,
            // a shuffle pair and a legal path to Sequence. A direct LIGHT
            // Fiend can instead bridge through Sprind into Crystal Rose.
            bool bridge = t.Field.Contains(Moon) || t.Field.Contains(Requiem);
            if (bridge && !t.GemOnly && !t.Redirect && !t.DeckLock && t.Extra.Contains(Sequence) &&
                t.Extra.Contains(Lacrima) && (t.Deck.Contains(Engraver) || t.Grave.Contains(Engraver)) &&
                (t.Deck.Contains(Crimson) || t.Hand.Contains(Crimson)) &&
                t.Space >= (t.Field.Contains(CardId.Phantom) ? 1 : 2))
            {
                if (t.Extra.Contains(Caesar)) v += t.Tax ? 60 : 560;
                if (t.Field.Contains(CardId.Rose) && t.Field.Contains(CardId.Phantom)) v += 160;
                if (t.Field.Contains(CardId.Phantom) && t.Extra.Contains(CardId.Shadow)) v += 260;
                // Two distinct remaining non-links support I:P after
                // Engraver, including a spare Nepyrim beside Seraphinite.
                if (t.Extra.Contains(CardId.Masquerena) && t.Field.Contains(CardId.Nepyrim) &&
                    t.Field.Contains(CardId.Seraphinite)) v += 290;
                if (t.Hand.Contains(CardId.Nepyrim) && t.CanNormal) v += 45;
                if (t.Field.Contains(Requiem) && t.Deck.Contains(CardId.Crystal) && t.Extra.Contains(CardId.Sprind) &&
                    t.Deck.Contains(CardId.Nepyrim) && t.Search && !t.NoBanish && t.Hand.Count > 0) v += 205;
            }
            return v;
        }

        // A single public interruption may remove the opening search,
        // summon or effect. Preserve its paid cost, then measure the best
        // independent one-step recovery from the remaining resources.
        private static int Risk(Table t, Move a, int grade, Budget budget, Offers menu)
        {
            if (t.EnemyHand == 0 || t.Shield) return 0;
            if (budget.Full) return 0;
            Table stopped = Advance(t, a, true);
            int best = Grade(stopped);
            budget.Nodes++;
            foreach (Move next in Lines(stopped).Take(9))
            {
                if (budget.Full) break;
                if (a.Id == next.Id && a.Kind == next.Kind && a.Offset == next.Offset) continue;
                best = Math.Max(best, Grade(Advance(stopped, next, false)));
                budget.Nodes++;
            }
            int risk = Math.Min(150, Math.Max(0, grade - best) / 3);
            // Negating the search on a normal summon still leaves Nepyrim
            // and its independent extra-normal effect. Negating Dispersion
            // first consumes that mode and leaves no free search in hand.
            // Compare the cost of losing this second starter, including the
            // actual Armadillo, Hollowcore and Fusion stock it can reach.
            if (a.Id == CardId.Dispersion && a.Mode == 2 && t.CanNormal && t.Space >= 3 && !t.Redirect &&
                !t.RedirectSpells && t.Open(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 1) &&
                t.Hand.Contains(CardId.Nepyrim) && !t.Field.Contains(CardId.Nepyrim) && t.Search &&
                t.Open(CardId.Hollow) && !t.Hand.Contains(CardId.Hollow) && t.Deck.Contains(CardId.Hollow) &&
                t.Deck.Contains(CardId.Armadillo) && t.Deck.Contains(CardId.Fusion) && t.Extra.Contains(CardId.Phantom) &&
                !t.Hand.Contains(CardId.Brilliant) && !t.Hand.Contains(CardId.Armadillo) && !budget.Full &&
                budget.Nodes <= Budget.MaxNodes - 4 && menu.Accepts(new Move(CardId.Nepyrim)))
            {
                var reserve = Advance(t, new Move(CardId.Nepyrim), true);
                reserve = Advance(reserve, new Move(CardId.Dispersion, CardLocation.Hand)
                    { Mode = 2, Add = CardId.Armadillo }, false);
                reserve = Advance(reserve, new Move(CardId.Nepyrim, CardLocation.MonsterZone, 1)
                    { Monster = CardId.Armadillo }, false);
                budget.Nodes += 3;
                if (reserve.Hand.Contains(CardId.Hollow) && reserve.Space > 0 && !budget.Full)
                {
                    reserve = Advance(reserve, new Move(CardId.Hollow, CardLocation.Hand) { Cost = CardId.Fusion }, false);
                    budget.Nodes++;
                    if (reserve.Zone(true, false, CardId.Hollow, CardId.Nepyrim) >= 0)
                        risk += Math.Max(0, Grade(reserve) - best) + 240;
                }
            }
            return risk;
        }

        // After Tract, Lurrie alone can make Requiem. Normal Summoning
        // Crimson first leaves an extra body blocking Hollowcore later
        // and spends the summon needed for Nepyrim after Quartz.
        private static bool PreserveTractNormal(Table t, Offers menu)
        {
            if (t.Normals <= 0 || !t.CanLink || t.Redirect || t.DeckLock || !t.Open(Requiem) ||
                !t.Open(Engraver, 2) || !t.Extra.Contains(Sequence) || !t.Extra.Contains(Lacrima) ||
                !t.Extra.Contains(CardId.Sprind) || !t.Deck.Contains(CardId.Crystal)) return false;
            // Open with Tract while Lurrie can supply Requiem. If that
            // search is stopped, Crimson remains available on the next menu.
            if (t.Field.Count == 0)
            {
                int engravers = t.Deck.Count(id => id == Engraver);
                bool deckCrimson = t.Deck.Contains(Crimson);
                // With both Crimson in hand, Requiem can summon one and
                // leave the other for Nepyrim, even when Tract adds Lurrie.
                bool bothCrimson = t.Hand.Count(id => id == Crimson) == 2;
                bool lastEngraver = engravers == 1 && t.Hand.Contains(Engraver);
                bool deckLurrie = t.Deck.Contains(CardId.Lurrie) &&
                    (deckCrimson && engravers > 0 || bothCrimson && (engravers > 1 || lastEngraver));
                // If only Engraver is searchable, add and discard it before
                // the Lurrie Normal. Otherwise Tract can bring Lurrie back
                // after Engraver pays it, crowding out I:P.
                bool drawnLurrie = t.Hand.Contains(CardId.Lurrie) &&
                    (engravers > 1 && (deckCrimson || bothCrimson) ||
                        lastEngraver && (deckCrimson || bothCrimson && menu.Accepts(new Move(CardId.Lurrie))));
                return menu.HandTract && t.Space == 5 && t.FreeSpells > 0 && t.Search && !t.RedirectSpells &&
                    !t.NoBanish && !t.Tax && !t.RequiemSummoned && t.Zone(true, false) >= 0 &&
                    t.Hand.Contains(CardId.Tract) && t.Open(CardId.Tract) &&
                    (drawnLurrie || deckLurrie) &&
                    t.Open(CardId.Lurrie) && t.Open(Crimson) &&
                    t.Deck.Contains(CardId.Nepyrim) && t.Open(CardId.Nepyrim, 2);
            }
            return t.Field.Count == 1 && t.Grave.Contains(CardId.Tract) &&
                (t.Grave.Contains(Engraver) || t.Open(Crimson) && t.Deck.Contains(Engraver)) &&
                t.Original.Any(c => c.Id == CardId.Lurrie &&
                    (c.Race & (int)CardRace.Fiend) != 0 && (c.Attribute & (int)CardAttribute.Light) != 0) &&
                menu.Accepts(new Move(Requiem, CardId.Lurrie)) && t.Zone(true, false, CardId.Lurrie) >= 0;
        }

        private static Table Search(Table table, Offers menu, Budget budget)
        {
            var beam = new List<Table> { table };
            Table best = null;
            int floor = Grade(table);
            for (int d = 0; d < 12 && beam.Count > 0 && !budget.Full; d++)
            {
                var visited = new Dictionary<string, Table>();
                foreach (Table t in beam)
                {
                    if (budget.Full) break;
                    foreach (Move a in Lines(t))
                    {
                        if (budget.Full) break;
                        if (d == 0 && !menu.Accepts(a)) continue;
                        if (d == 0 && a.Kind == ExecutorType.Summon &&
                            (a.Id == Crimson || a.Id == CardId.Lurrie && t.Hand.Contains(Engraver) && !t.Deck.Contains(Crimson)) &&
                            PreserveTractNormal(t, menu)) continue;
                        if (a.Kind == ExecutorType.SpSummon && t.Zone(true, false, a.Pair) < 0) continue;
                        var n = Advance(t, a, false);
                        budget.Nodes++;
                        if (n.Space < 0) continue;
                        int grade = Grade(n);
                        if (d == 0)
                        {
                            n.Expected = n.Visible();
                            n.Risk = Risk(t, a, grade, budget, menu);
                        }
                        n.Value = grade - n.Risk;
                        if (n.Value > floor && (best == null || best.Value < n.Value)) best = n;
                        string k = n.Key();
                        Table old;
                        if (!visited.TryGetValue(k, out old) || old.Value < n.Value) visited[k] = n;
                    }
                }
                beam = visited.Values.OrderByDescending(c => c.Value).Take(18).ToList();
            }
            return best;
        }

        [System.Diagnostics.Conditional("DEBUG")]
        private static void Trace(string message)
        {
            Logger.DebugWriteLine("[GemKnight/PLAN] " + message);
        }

        private bool Decide()
        {
            MainPhase menu = Duel.MainPhase;
            if (menu == null || Duel.Player != 0 || Duel.CurrentChain.Count != 0 || AI.SelectingEffectYn ||
                Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2 || ReferenceEquals(menu, _menu)) return false;
            _menu = menu;
            _responding = _stop = false;
            _chosen = null;
            if (_lifetime.IsCancellationRequested || !Bot.DeckTrackingActive) return false;
            var budget = new Budget { Token = _lifetime.Token };
            Table now = ReadTable();
            if (_committed != null)
            {
                Trace(_committed.Expected == now.Visible() ? "prediction matched" : "replan from changed resources");
                _committed = null;
            }
            int damage = now.Original.Where(c => c.CanAttack).Sum(c => c.Attack);
            bool lethal = !now.Redirect && !_allNoDirect && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1 &&
                menu.CanBattlePhase && (now.EnemyCount == 0 && damage >= Enemy.LifePoints || LacrimaLethal(now));
            _stop = lethal || now.Tax && (now.Shield || Field(Caesar) || Field(CardId.Shadow));
            if (_stop || Field(Moon) || Field(Requiem) || Field(Sequence) || Field(CardId.Sprind) ||
                Field(CardId.Shadow) || Field(Caesar) || Field(CardId.Masquerena) ||
                Field(Crimson) && Grave(Requiem)) return false;
            bool entered = false;
            try
            {
                entered = Capacity.Wait(Math.Max(0, Budget.Milliseconds - (int)budget.Clock.ElapsedMilliseconds), budget.Token);
                if (!entered || budget.Expired) return false;
                var result = Search(now, new Offers(menu), budget);
                if (budget.Expired) return false;
                _chosen = result;
                Trace("nodes=" + budget.Nodes + (result == null ? " no improvement" : " value=" + result.Value +
                    " risk=" + result.Risk + " depth=" + result.Depth + " first=" + result.First.Id +
                    " pick=" + result.First.Add + " body=" + result.First.Monster));
            }
            catch (OperationCanceledException) { _chosen = null; }
            finally { if (entered) Capacity.Release(); }
            return false;
        }

        private bool TryPlan()
        {
            Decide();
            if (_responding || _chosen == null || _lifetime.IsCancellationRequested || AI.SelectingEffectYn ||
                Duel.CurrentChain.Count != 0 || !ReferenceEquals(_menu, Duel.MainPhase)) return false;
            Move a = _chosen.First;
            if (a.Kind != Type || !a.Match(Card) || !new Offers(Duel.MainPhase).Accepts(a)) return false;
            if (Type == ExecutorType.Activate && (!Ready() || Index(a.Id, ActivateDescription) != a.Offset)) return false;
            // A copied name enables the Link, but does not guarantee a
            // Fusion. Recheck the same fallback before queuing materials.
            if (Type == ExecutorType.SpSummon && a.Id == CardId.Phantom && a.Pair.Contains(CardId.Crystal) &&
                a.Pair.Contains(CardId.Nepyrim) && !DefaultCheckWhetherBotCanSearch() &&
                !CanRecoverPhantom(CardId.Crystal)) return false;
            if (Type == ExecutorType.SpSummon && !Spend(a.Pair)) return false;
            if (a.Id == CardId.Hollow && Type == ExecutorType.Activate) AI.SelectCard(a.Cost);
            if (a.Id == CardId.Quartz && Type == ExecutorType.Activate) _quartz = Card;
            if (a.Id == CardId.Dispersion) _mode = a.Mode;
            _committed = _chosen;
            _chosen = null;
            return true;
        }

        private ClientCard _quartz;

        private void Disconnect(Exception error)
        {
            _lifetime.Cancel();
            _chosen = _committed = null;
        }

        public override void OnSelectChain(IList<ClientCard> cards)
        {
            base.OnSelectChain(cards);
            _forestLink = null;
            if (Duel.Player == 1 && Duel.CurrentChainInfo.Count == 1 &&
                Duel.CurrentChainInfo[0].IsActivateCode(CardId.DeepForest) &&
                cards.Any(c => c.Controller == 0 && c.Location == CardLocation.MonsterZone &&
                    c.Id == CardId.Masquerena && c.IsFaceup() && Bot.MonsterZone.Contains(c) &&
                    !DefaultCheckWhetherCardIsNegated(c)))
                _forestLink = Duel.CurrentChainInfo[0];
            _responding = true;
            _chosen = null;
            _menu = Duel.MainPhase;
        }

        // Shangri-Ira hints its target at activation, before the next
        // chain link exists. Only install it if that exact link resolves.
        private const int ShangriIra = 73542331; // Kashtira Shangri-Ira
        private int _announcedZones;
        private readonly Dictionary<ClientCard, int> _sealed = new Dictionary<ClientCard, int>();
        private readonly Dictionary<int, int> _zoneLinks = new Dictionary<int, int>();

        public override void OnHintZone(int player, int zone)
        {
            base.OnHintZone(player, zone);
            if (player == 1) _announcedZones = (zone >> 16) & 0x1f1f;
        }

        public override void OnChaining(int player, ClientCard card)
        {
            base.OnChaining(player, card);
            _forestLink = null;
            if (player == 1 && card != null && card.IsFaceup() && card.Id == ShangriIra && _announcedZones != 0)
                _zoneLinks[Duel.CurrentChainInfo.Count + 1] = _announcedZones;
            _announcedZones = 0;
            _responding = true;
            _pending = _targetStage = 0;
            _chosen = null;
            if (player == 1) _committed = null;
        }

        public override void OnChainSolved(int chainIndex)
        {
            base.OnChainSolved(chainIndex);
            var link = Duel.GetCurrentSolvingChainInfo();
            int mask;
            if (link != null && link.ActivatePlayer == 1 && link.ActivateId == ShangriIra &&
                _zoneLinks.TryGetValue(chainIndex, out mask) && !Duel.IsCurrentSolvingChainNegated() &&
                link.RelatedCard != null && link.RelatedCard.IsFaceup() && Enemy.MonsterZone.Contains(link.RelatedCard))
            {
                int previous;
                _sealed.TryGetValue(link.RelatedCard, out previous);
                _sealed[link.RelatedCard] = previous | mask;
            }
            if (link == null || link.ActivatePlayer != 0) return;
            int id = link.ActivateId, offset = Index(id, link.ActivateDescription);
            bool set = id == CardId.Quartz && (_quartz != null && link.RelatedCard == _quartz ||
                link.ActivateLocation == CardLocation.Hand);
            if (id == CardId.Quartz && !set) offset = 1;
            if (id == CardId.Crystal && link.ActivateLocation == CardLocation.Grave) offset = 1;
            if (offset >= 0 && id != CardId.Fusion && id != CardId.Dispersion) _uses.Add(id * 16 + offset);
            if (id == CardId.Dispersion)
            {
                if (_mode == 1) _dispersionFusion = true;
                if (_mode == 2)
                {
                    _dispersionSearch = true;
                    _failedSearch = Duel.IsCurrentSolvingChainNegated();
                    if (_failedSearch && _mirrorDispersion != null && link.RelatedCard == _mirrorDispersion)
                        _mirrorSearchNegated = true;
                }
                _mode = 0;
            }
            if (Duel.IsCurrentSolvingChainNegated())
            {
                _committed = null;
                return;
            }
            if (set) _gemOnly = true;
            if (id == CardId.LittleKnight && offset == 0) _allNoDirect = true;
            if (id == CardId.Crystal && link.ActivateLocation == CardLocation.MonsterZone &&
                link.RelatedCard != null && link.RelatedCard.IsFaceup() && Bot.MonsterZone.Contains(link.RelatedCard) &&
                (_sentForCopy == link.RelatedCard || Knight(link.RelatedCard.CurrentCode))) _copy = link.RelatedCard;
        }

        public override void OnSummoning()
        {
            base.OnSummoning();
            if (Duel.LastSummonPlayer != 0) return;
            _summons++;
            if (Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.ActivateId == CardId.Nepyrim &&
                Index(c.ActivateId, c.ActivateDescription) == 1)) return;
            if (_normalUsed) _serSpent = true;
            _normalUsed = true;
        }

        public override void OnSpSummoned()
        {
            base.OnSpSummoned();
            if (Duel.LastSummonPlayer != 0) return;
            _summons += Math.Max(1, Duel.LastSummonedCards.Count);
            // Returning Requiem to the Extra Deck cannot refresh its summon.
            if (Duel.LastSummonedCards.Any(c => c != null && c.Id == Requiem)) _requiemSummoned = true;
        }

        public override void OnMove(ClientCard card, int previousControler, int previousLocation, int currentControler, int currentLocation)
        {
            base.OnMove(card, previousControler, previousLocation, currentControler, currentLocation);
            _chosen = null;
            if (card == null) return;
            if ((CardLocation)previousLocation == CardLocation.MonsterZone)
            {
                _sealed.Remove(card);
                _noDirect.Remove(card);
                if (_copy == card) _copy = null;
                // A hand shuffle reassigns IDs to slots without moving
                // LastLocation. Record the return against the pending spell.
                if (previousControler == 0 && currentControler == 0 && card.Id == CardId.Nepyrim &&
                    (CardLocation)currentLocation == CardLocation.Hand && Duel.SolvingChainIndex > 1)
                    _returnedNepyrim = Duel.CurrentChainInfo.FirstOrDefault(c => c.ActivatePlayer == 0 &&
                        c.ActivateLocation == CardLocation.SpellZone && c.IsActivateCode(CardId.Dispersion));
            }
            if (currentControler == 0 && (CardLocation)currentLocation == CardLocation.Grave && Knight(card.Id) &&
                ((CardLocation)previousLocation == CardLocation.Deck || (CardLocation)previousLocation == CardLocation.Hand))
            {
                ChainInfo mill = RouteLink();
                if (mill != null && mill.ActivateId == CardId.Crystal && mill.ActivateLocation == CardLocation.MonsterZone)
                    _sentForCopy = mill.RelatedCard;
            }
            if (currentControler != 0 || (CardLocation)currentLocation != CardLocation.MonsterZone ||
                (CardLocation)previousLocation != CardLocation.Extra) return;
            ChainInfo link = RouteLink();
            if (link != null && link.ActivateId == CardId.Phantom && Index(link.ActivateId, link.ActivateDescription) == 1)
                _noDirect.Add(card);
        }

        public override void OnPosChange(ClientCard card, int previousPosition, int currentPosition)
        {
            base.OnPosChange(card, previousPosition, currentPosition);
            if (card != null && (currentPosition & (int)CardPosition.FaceDown) != 0)
            {
                _sealed.Remove(card);
                _noDirect.Remove(card);
                if (card == _copy) _copy = null;
            }
        }

        public override void OnNewPhase()
        {
            base.OnNewPhase();
            _menu = Duel.MainPhase;
            _chosen = _committed = null;
            _responding = _stop = false;
        }

        // Costs and targets precede OnChaining. Keep only the pending
        // source, then intersect each request with the actual candidates.
        private int _pending, _targetStage;

        private bool Payment(int id)
        {
            _targetStage = 0;
            _pending = id;
            return true;
        }

        private bool ProtectedMindMirrorForce()
        {
            if (!Respond() || Duel.SolvingChainIndex != 0) return false;
            var trap = Duel.CurrentChainInfo.LastOrDefault();
            return trap != null && trap.ActivatePlayer == 1 && trap.ActivateLocation == CardLocation.SpellZone &&
                trap.IsActivateCode(CardId.MindMirrorForce) && trap.RelatedCard == Duel.GetCurrentChainCard() &&
                Bot.GetFaceupMonsters().Count + Bot.GetSpells().Count(c => c.IsFaceup()) >= 5;
        }

        private bool LittleKnightEffect()
        {
            if (!Ready()) return false;
            if (Index(Card.Id, ActivateDescription) == 1)
            {
                // A fifth face-up card protects Mind Mirror Force. Move Rose
                // and the responding Shadow out of its way until the End Phase.
                if (Duel.Player == 1 && Duel.CurrentChainInfo.Count == 2 && ProtectedMindMirrorForce() &&
                    !Card.IsDisabled() && !ReadTable().NoBanish)
                {
                    var first = Duel.CurrentChainInfo[0];
                    var rose = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Rose);
                    if (rose != null && first.ActivatePlayer == 0 && first.IsActivateCode(CardId.Shadow) &&
                        first.ActivateLocation == CardLocation.MonsterZone && first.RelatedCard != null &&
                        first.RelatedCard.Id == CardId.Shadow && Bot.GetFaceupMonsters().Contains(first.RelatedCard))
                    {
                        AI.SelectCard(rose);
                        AI.SelectNextCard(first.RelatedCard);
                        return true;
                    }
                }
                return Respond() && Enemy.GetFaceupMonsters().Count > 0 && Payment(Card.Id);
            }
            return (EnemyBoard() || Enemy.Graveyard.Count > 0) && Payment(Card.Id);
        }

        private bool SprindEffect()
        {
            if (!Ready()) return false;
            if (Index(Card.Id, ActivateDescription) == 1)
                return Duel.LastSummonPlayer == 1 && Enemy.GetFaceupMonsters().Count > 0 &&
                    Bot.GetFaceupMonsters().Any(c => c.RawOverlays.Count > 0) && Payment(CardId.Sprind);
            return Bot.HasInDeck(CardId.Crystal);
        }

        private bool QuartzEffect()
        {
            if (Card.Location != CardLocation.Hand) return true;
            if (_gemOnly || Field(CardId.Brilliant) || Hand(CardId.Brilliant) || Field(Moon) || Field(Sequence) ||
                !Bot.HasInDeck(CardId.Brilliant) || Enemy.GetMonsterCount() == 0) return false;
            _quartz = Card;
            return true;
        }

        private static IList<ClientCard> SelectFuel(IList<ClientCard> cards, int count)
        {
            var fuel = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Grave && Knight(c.Id))
                .Distinct().OrderBy(c => c.Id == CardId.Dispersion ? 0 : c.Id == CardId.Hollow ? 4 :
                    c.Id == CardId.Fusion ? 3 : c.Id == CardId.Nepyrim || c.Id == CardId.Quartz ? 2 : 1)
                .Take(count).ToList();
            return fuel.Count == count ? fuel : null;
        }

        public override IList<ClientCard> OnSelectCard(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            // Native payment can arrive after the link has been announced,
            // while an effect-YN client may request it before OnChaining.
            ChainInfo link = RouteLink();
            if (_mirrorDiscard != null && hint == HintMsg.Discard && min == 1 && max == 1 &&
                Duel.SolvingChainIndex == 0 && !AI.HaveSelectedCards() &&
                (_pending == CardId.Shadow && Duel.CurrentChain.Count == 0 || MirrorShadowLink(link)) &&
                Bot.Hand.Contains(_mirrorDiscard) && cards.Contains(_mirrorDiscard)) return new[] { _mirrorDiscard };
            if (hint == HintMsg.Remove && min == 1 && max == 1 && !AI.HaveSelectedCards() &&
                Duel.SolvingChainIndex == 0 && (_pending == CardId.Crystal && Duel.CurrentChain.Count == 0 ||
                link != null && link.ActivateId == CardId.Crystal && link.ActivateLocation == CardLocation.Grave))
            {
                _pending = 0;
                var cost = Prefer(cards.Where(c => c.Location == CardLocation.Grave &&
                    c.HasType(CardType.Fusion)).ToList(), min, max, CrystalFuel);
                if (cost != null) return cost;
            }
            if (_pending == 0 && hint == HintMsg.Remove && link != null && max > 0 &&
                (link.ActivateId == CardId.Hollow && min == 2 && max == 2 ||
                 link.ActivateId == CardId.Rose && min == 1 && max == 1))
            {
                var cost = SelectFuel(cards, min);
                if (cost != null) return cost;
            }
            if (_pending != 0 && max > 0 && !AI.HaveSelectedCards())
            {
                IList<ClientCard> result = null;
                if ((_pending == CardId.Rose || _pending == CardId.Hollow) && hint == HintMsg.Remove)
                    result = SelectFuel(cards, Math.Max(1, min));
                if (_pending == CardId.LittleKnight && hint == HintMsg.Remove)
                {
                    if (_targetStage == 0 && cards.All(c => c.Controller == 0))
                        result = Prefer(cards, min, max, CardId.LittleKnight, CardId.Masquerena);
                    else result = Threat(cards, min, max);
                }
                if (_pending == CardId.Sprind && hint == HintMsg.ReturnToHand ||
                    _pending == CardId.Rose && hint == HintMsg.Destroy) result = Threat(cards, min, max);
                if (_pending == CardId.Shadow && cards.All(c => c.Controller == 0 && c.Location == CardLocation.Hand))
                    result = Prefer(cards, min, max, CardId.Fusion, CardId.Garnet, CardId.Lazuli);
                if (result != null)
                {
                    _targetStage++;
                    return result;
                }
            }
            return base.OnSelectCard(cards, min, max, hint, cancelable);
        }

        private static bool RecyclableKnight(ClientCard c)
        {
            return c.Controller == 0 && (c.Location == CardLocation.Grave ||
                c.Location == CardLocation.Removed && c.IsFaceup()) && Knight(c.CurrentCode) && GemMonster(c.CurrentCode);
        }

        private bool MasterClearsWall(ClientCard master, int wall)
        {
            if (master == null || master.Data == null || wall <= 0 || Duel.Turn <= 1 || Duel.Player != 0 ||
                Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase ||
                Bot.GetFaceupMonsters().Any(c => c.IsAttack() && !c.Attacked && c.GetAttackPower() > wall)) return false;
            // Phantom returns three Knights. Use banished ones first so only
            // the remaining graveyard payments reduce Master's ATK.
            int fromGrave = Math.Max(0, 3 - Bot.Banished.Count(RecyclableKnight));
            if (Bot.Graveyard.Count(RecyclableKnight) < fromGrave) return false;
            int power = master.Data.Attack;
            if (!DefaultCheckWhetherCardIdIsNegated(CardId.Master) &&
                !Bot.HasInSpellZone(_CardId.SkillDrain, true, true) && !Enemy.HasInSpellZone(_CardId.SkillDrain, true, true))
                power += 100 * (Bot.Graveyard.Count(c => GemMonster(c.CurrentCode)) - fromGrave);
            return power > wall;
        }

        private bool KeepSeraphiniteRoute()
        {
            if (_gemOnly) return false;
            // A spent Extra Deck card can already be on the field as
            // part of the Fiendsmith line. Preserve that continuation.
            if (Bot.GetFaceupMonsters().Any(c => c.IsCode(Moon, Requiem, Crimson, Engraver, Sequence, Lacrima,
                Caesar, CardId.Sprind, CardId.Masquerena, CardId.Shadow))) return true;
            return Bot.HasInExtra(Moon) && Bot.HasInExtra(Requiem) && Bot.HasInExtra(Sequence) && Bot.HasInExtra(Lacrima) &&
                (!Bot.DeckTrackingActive || Live(Crimson) && (Live(Engraver) || Grave(Engraver)));
        }

        // Without Veiler for the Shadow finish, protect Sequence from a
        // visible graveyard shuffle. Lady can supply Zirconia's Knight
        // while Hollowcore and two other Knights stay available to negate.
        private bool ProtectSequence()
        {
            if (Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || _allNoDirect || _gemOnly ||
                !Field(Moon) || !Bot.HasInExtra(Sequence) || !Bot.HasInExtra(Lacrima) ||
                Hand(CardId.EffectVeiler) || !Grave(CardId.Hollow) || _uses.Contains(CardId.Hollow * 16 + 1) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Hollow) ||
                Bot.Graveyard.Count(c => Knight(c.CurrentCode) && !c.IsCode(CardId.Hollow, CardId.Rose)) < 2 ||
                !Enemy.Graveyard.Any(c => c.IsCode(CardId.Mudora, CardId.Keldo) && !DefaultCheckWhetherCardIsNegated(c)))
                return false;
            Table t = ReadTable();
            return !t.NoBanish && !t.Redirect && t.Wall > 0 &&
                !Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                    c.IsCode(CardId.SoulDrain, CardId.Necrovalley));
        }

        // The extra Normal Summon and the Fusion resolve on separate links.
        // Recheck the wall and the actual Fusion choices after an interruption.
        private IList<ClientCard> SelectBattleFusion(int source, IList<ClientCard> cards, int min, int max, int hint)
        {
            var link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || link.ActivateLocation != CardLocation.MonsterZone ||
                link.ActivateDescription != Util.GetStringId(source, 1)) return null;
            if (source == CardId.Phantom && hint == HintMsg.FusionMaterial && min <= 2 && ProtectSequence())
            {
                var pool = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                    c.CurrentCode == c.Id && Bot.Graveyard.Contains(c)).ToList();
                var lady = pool.FirstOrDefault(c => c.Id == CardId.Rose);
                var rock = pool.FirstOrDefault(c => c.Id == CardId.Armadillo && c.HasRace(CardRace.Rock));
                if (lady != null && rock != null)
                    return Prefer(new[] { lady, rock }, min, max, CardId.Rose, CardId.Armadillo);
            }
            if (link == _recycledMaster && hint == HintMsg.FusionMaterial)
            {
                int count = Math.Max(1, min);
                if (count > max || _diamondSelected.Count + count > 3) return null;
                var picks = cards.Where(RecyclableKnight).Distinct().Where(c => !_diamondSelected.Contains(c))
                    .OrderBy(c => c.Location != CardLocation.Removed).ThenBy(c => c.Id == CardId.Hollow)
                    .Take(count).ToList();
                if (picks.Count != count) return null;
                _diamondSelected.AddRange(picks);
                return picks;
            }
            if (link == _zirconia && hint == HintMsg.FusionMaterial)
            {
                var pool = cards.Where(c => c.Controller == 0 && (c.Location == CardLocation.Grave ||
                    c.Location == CardLocation.Removed && c.IsFaceup())).Distinct().ToList();
                if (min == 2 && max >= 2)
                {
                    foreach (var knight in pool.Where(c => Knight(c.CurrentCode))
                        .OrderBy(c => c.Id != CardId.Nepyrim).ThenBy(c => c.Id == CardId.Hollow))
                    {
                        var rock = pool.FirstOrDefault(c => c != knight && c.HasRace(CardRace.Rock));
                        if (rock != null) return new[] { knight, rock };
                    }
                    return null;
                }
                return Prefer(pool, min, max, CardId.Nepyrim, CardId.Lazuli, CardId.Armadillo, CardId.Crystal,
                    CardId.Quartz, CardId.Garnet, CardId.Hollow);
            }
            if (min != 1 || max != 1 || Field(CardId.Rose) ||
                Field(CardId.Seraphinite) && (source != CardId.Phantom || KeepSeraphiniteRoute())) return null;
            if (source == CardId.Nepyrim && hint == HintMsg.Summon && Bot.GetMonsterCount() == 1 &&
                !Hand(CardId.Armadillo) && PhantomBattleFusion(BattleWall()) == CardId.Zirconia)
                return Prefer(cards.Where(c => c.Location == CardLocation.Hand).ToList(), min, max, CardId.Lazuli);
            if (source == CardId.Phantom && hint == HintMsg.SpSummon)
            {
                int wall = BattleWall();
                var offered = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Extra).ToList();
                var fusion = offered.FirstOrDefault(c => c.Id == CardId.Zirconia);
                if (fusion != null && PhantomBattleFusion(wall, offered.Any(c => c.Id == CardId.Rose)) == CardId.Zirconia)
                    _zirconia = link;
                else
                {
                    if (offered.Any(c => c.Id != CardId.Master && c.Data != null && c.Data.Attack > wall)) return null;
                    fusion = offered.FirstOrDefault(c => c.Id == CardId.Master);
                    if (!MasterClearsWall(fusion, wall)) return null;
                    _recycledMaster = link;
                    _diamondSelected.Clear();
                }
                _committed = null;
                return new[] { fusion };
            }
            return null;
        }

        private IList<ClientCard> Intended(int source, IList<ClientCard> cards, int min, int max, int hint)
        {
            if (_committed == null || _lifetime.IsCancellationRequested || _committed.First.Id != source) return null;
            Move a = _committed.First;
            if (hint == HintMsg.AddToHand && a.Add != 0) return Prefer(cards, min, max, a.Add);
            if (hint == HintMsg.Discard && a.Discard != 0) return Prefer(cards, min, max, a.Discard);
            if (a.Monster != 0 && (hint == HintMsg.SpSummon || hint == HintMsg.Summon ||
                source == CardId.Crystal && hint == HintMsg.ToGrave)) return Prefer(cards, min, max, a.Monster);
            if (hint != HintMsg.FusionMaterial || a.Pair.Length < 2 || a.Kind != ExecutorType.Activate) return null;
            if (a.Monster == CardId.Master)
            {
                var picks = new List<ClientCard>();
                int countNeeded = Math.Max(1, min);
                var remaining = a.Pair.ToList();
                foreach (var existing in _diamondSelected) remaining.Remove(existing.Id);
                foreach (var id in remaining)
                {
                    var offered = cards.FirstOrDefault(c => c.Controller == 0 && c.Id == id && Knight(c.CurrentCode) &&
                        !_diamondSelected.Contains(c) && !picks.Contains(c) &&
                        (c.Location == CardLocation.Hand || c.Location == CardLocation.MonsterZone));
                    if (offered != null) picks.Add(offered);
                    if (picks.Count == countNeeded && countNeeded <= max)
                    {
                        _diamondSelected.AddRange(picks);
                        return picks;
                    }
                }
                return null;
            }
            ChainInfo link = RouteLink();
            if (_fusion != link)
            {
                _fusion = link;
                _firstMaterial = 0;
            }
            var choice = new List<ClientCard>();
            int count = Math.Max(1, min);
            foreach (int id in a.Pair)
            {
                if (id == _firstMaterial) continue;
                ClientCard card = cards.FirstOrDefault(c => c.Controller == 0 && c.Id == id && !choice.Contains(c) &&
                    (source == CardId.Phantom ? c.Location == CardLocation.Grave || c.Location == CardLocation.Removed :
                    source == CardId.Fusion ? c.Location == CardLocation.Hand || c.Location == CardLocation.MonsterZone :
                    c.Location == CardLocation.Deck));
                if (card != null) choice.Add(card);
                if (choice.Count == count && count <= max)
                {
                    _firstMaterial = choice[0].Id;
                    return choice;
                }
            }
            return null;
        }

        private bool DirectAllowed(ClientCard attacker)
        {
            return !_allNoDirect && !_noDirect.Contains(attacker);
        }

        private ClientCard Lethal(ClientCard attacker, IEnumerable<ClientCard> targets)
        {
            foreach (var target in targets.Where(c => c.Controller == 1 && c.IsFaceup() && c.IsAttack()).OrderBy(c => c.Attack))
            {
                attacker.RealPower = attacker.GetAttackPower();
                target.RealPower = GetBattleTargetPower(target);
                if (OnPreBattleBetween(attacker, target) && Enemy.LifePoints > 0 &&
                    attacker.RealPower - target.RealPower >= Enemy.LifePoints) return target;
            }
            return null;
        }

        public override ClientCard OnSelectAttacker(IList<ClientCard> attackers, IList<ClientCard> defenders)
        {
            var finisher = attackers.FirstOrDefault(c => Lethal(c, defenders) != null);
            if (finisher != null) return finisher;
            // Spend a restricted attack on a blocker, keeping an unrestricted
            // attacker for a later open lane.
            return attackers.FirstOrDefault(c => !DirectAllowed(c) && defenders.Any(t => t.IsFaceup() &&
                t.GetDefensePower() < c.GetAttackPower() && !t.IsMonsterDangerous()));
        }

        public override IList<ClientCard> OnSelectLegalAttackTarget(ClientCard attacker, ClientCard preferred,
            IList<ClientCard> legalTargets, bool cancelable)
        {
            if (attacker == null || legalTargets == null) return null;
            var target = Lethal(attacker, legalTargets);
            return target == null ? null : new List<ClientCard> { target };
        }

        public override bool OnSelectBattleReplay()
        {
            if (Enemy.GetMonsterCount() == 0 && !DirectAllowed(Bot.BattlingMonster)) return false;
            return base.OnSelectBattleReplay();
        }

        public override BattlePhaseAction OnSelectAttackTarget(ClientCard attacker, IList<ClientCard> defenders)
        {
            if (defenders.Count == 0 && !DirectAllowed(attacker)) return null;
            var winner = Lethal(attacker, defenders);
            return winner == null ? base.OnSelectAttackTarget(attacker, defenders) : AI.Attack(attacker, winner);
        }

        private const int KashtiraBirth = 69540484; // Kashtira Birth

        private bool ClearRestriction()
        {
            if (!Ready()) return false;
            return Enemy.GetSpells().Any(c => c.IsFaceup() && !c.IsDisabled() &&
                (c.IsCode(_CardId.MacroCosmos, _CardId.SkillDrain, _CardId.ImperialIronWall,
                    _CardId.DeckLockdown, _CardId.AntiSpellFragrance) ||
                 c.Id == KashtiraBirth && Enemy.GetFaceupMonsters().Any(m => m.HasSetcode(0x189))));
        }

        private bool ExpendableBackrow()
        {
            if (!Respond()) return false;
            var source = Duel.GetCurrentChainCard();
            if (source == null || !source.IsFaceup() || source.Id != CardId.HarpiesFeatherDuster) return false;
            // Do not exchange a monster negate or both Link bodies for
            // an empty lane or a spent Brilliant with no attached body.
            return !Bot.GetSpells().Any(c => !c.IsFaceup() || !c.IsDisabled() &&
                (c.Id != CardId.Brilliant || c.OwnTargets.Any(t => Bot.MonsterZone.Contains(t)) ||
                 Field(CardId.Seraphinite)));
        }

        private bool BoardAtRisk()
        {
            if (!Respond() || ExpendableBackrow()) return false;
            var source = Duel.GetCurrentChainCard();
            if (source == null || source.Controller != 1) return false;
            if (Duel.ChainTargets.Any(c => c != null && c.Controller == 0 && c.Location == CardLocation.MonsterZone &&
                c.IsFaceup() && c.IsCode(Caesar, CardId.Shadow, CardId.Masquerena, CardId.Rose, Sequence))) return true;
            if (!source.IsFaceup() && source.Location != CardLocation.Grave) return false;
            if (source.Id == CardId.HarpiesFeatherDuster) return Bot.GetSpellCount() >= 2;
            return Bot.GetMonsterCount() > 0 && source.IsCode(_CardId.DarkHole, _CardId.Raigeki, _CardId.LightningStorm,
                _CardId.TorrentialTribute, _CardId.MirrorForce, _CardId.InterruptedKaijuSlumber,
                _CardId.NibiruThePrimalBeing, _CardId.EvenlyMatched, _CardId.BlackRoseDragon);
        }

        private bool HasLastingTarget()
        {
            if (ExpendableBackrow()) return false;
            if (!Respond())
            {
                // A response already using our negate leaves no persistent
                // target when only the original normal spell is visible.
                if (Duel.LastChainPlayer == 0 && Duel.CurrentChainInfo.Any(link =>
                    link.ActivatePlayer == 0 && link.ActivateId == CardId.Hollow) &&
                    Enemy.GetMonsterCount() == 0 && Enemy.GetSpells().All(c => c.IsFaceup() &&
                        !c.HasType(CardType.Field) && !c.HasType(CardType.Continuous) && !c.HasType(CardType.Equip) &&
                        Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 1 && link.RelatedCard == c)))
                    return false;
                return EnemyBoard();
            }
            ClientCard resolving = Duel.GetCurrentChainCard();
            if (resolving == null || resolving.Location != CardLocation.SpellZone || !resolving.IsFaceup()) return EnemyBoard();
            if (resolving.HasType(CardType.Field) || resolving.HasType(CardType.Continuous) ||
                resolving.HasType(CardType.Equip)) return true;
            return !BoardAtRisk() && (Enemy.GetMonsterCount() > 0 || Enemy.GetSpells().Any(c => c != resolving));
        }

        private bool MasquerenaEffect()
        {
            if (!Ready() || Duel.Player != 1 || !HasLastingTarget() || !Bot.HasInExtra(CardId.LittleKnight)) return false;
            return Field(Sequence) || Field(CardId.Nepyrim) || Field(CardId.Hollow) || Field(CardId.Crystal);
        }

        public override IList<ClientCard> OnSelectLinkMaterial(IList<ClientCard> cards, int min, int max)
        {
            // I:P performs its Link Summon after the chain ends. Preserve the
            // two disruptions by using the monster that Shadow brought back.
            if (Duel.Player == 1 && Field(CardId.Masquerena))
                return Prefer(cards, min, max, Sequence, CardId.Crystal, CardId.Hollow, CardId.Nepyrim, CardId.Masquerena);
            return base.OnSelectLinkMaterial(cards, min, max);
        }

        private bool SmithStart()
        {
            return Grave(CardId.Tract) || !Field(CardId.Phantom) && !Grave(CardId.Phantom) && !Grave(Moon);
        }

        private bool EngraverExtension()
        {
            if (!Ready()) return false;
            if (Card.Location == CardLocation.Hand)
                return !Field(Sequence) && !Hand(CardId.Tract) && !Hand(CardId.Armadillo) && !Hand(CardId.Nepyrim) && !Hand(CardId.Dispersion)
                    && Searchable(CardId.Tract) && Live(CardId.Lurrie);
            if (Card.Location != CardLocation.Grave || Field(Engraver)) return false;
            if (EngraverAfterRedraw())
            {
                AI.SelectCard(Bot.Graveyard.First(c => c.Id == Lacrima));
                AI.SelectPosition(CardPosition.FaceUpAttack);
                return true;
            }
            if (!Field(Crimson) || !Grave(Moon) && !Grave(CardId.Lurrie) && !Grave(Crimson)) return false;
            AI.SelectCard(Moon, CardId.Lurrie, Crimson);
            return true;
        }

        // With one main zone left, Lacrima would return Engraver to hand.
        // Link the two non-Links first so both Level 6 Fiends fit for Caesar.
        private bool MakeRoomForLacrima()
        {
            var menu = Duel.MainPhase;
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || menu == null ||
                Duel.CurrentChain.Count != 0 || AI.SelectingEffectYn || _lifetime.IsCancellationRequested ||
                _stop || _gemOnly || !Bot.ExtraDeck.Contains(Card) || !menu.SpecialSummonableCards.Contains(Card) ||
                !Field(CardId.Crystal) || !Field(CardId.Seraphinite) || DrawTax(includeFuwalos: true) ||
                !Grave(Requiem) || !Grave(Crimson) || !Bot.Graveyard.Any(c => c.Id == Engraver && c.IsCanRevive()) ||
                !Bot.HasInExtra(Lacrima) || !Bot.HasInExtra(Caesar) || GraveRecoveryBlocked() ||
                Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) ||
                DefaultCheckWhetherCardIdIsNegated(Lacrima) || _uses.Contains(Lacrima * 16) ||
                _uses.Contains(Sequence * 16) || !menu.ActivableCards.Where((c, i) => c.Id == Sequence &&
                    menu.ActivableDescs[i] == Util.GetStringId(Sequence, 0) && Bot.MonsterZone.Contains(c) &&
                    c.IsFaceup() && !DefaultCheckWhetherCardIsNegated(c)).Any()) return false;
            var t = ReadTable();
            return t.Space == 1 && t.Original.Count(c => c.Slot < 5 && (t.Sealed & (1 << c.Slot)) == 0 &&
                !c.Has(CardType.Link) && (c.Id == CardId.Crystal || c.Id == CardId.Seraphinite)) == 2 &&
                t.Zone(true, false, CardId.Crystal, CardId.Seraphinite) >= 0 &&
                Spend(CardId.Crystal, CardId.Seraphinite);
        }

        private bool MakeMasquerena()
        {
            if (Field(Sequence) && Field(CardId.Phantom) && Field(CardId.Rose) && !Field(Caesar))
                return Spend(Crimson, CardId.Nepyrim) || Spend(CardId.Nepyrim, CardId.Nepyrim) || MakeRoomForLacrima();
            if (Field(Caesar) || (Field(CardId.Sprind) && !Field(CardId.Phantom) && Field(CardId.Rose)))
                return Spend(CardId.Seraphinite, CardId.Nepyrim) || Spend(CardId.Seraphinite, CardId.Hollow) || Spend(CardId.Armadillo, CardId.Nepyrim)
                    || Spend(CardId.Nepyrim, CardId.Nepyrim) || Spend(CardId.Armadillo, CardId.Crystal)
                    || Spend(CardId.Zirconia, CardId.Nepyrim) || Spend(CardId.Nepyrim, CardId.Crystal);
            return false;
        }

        private bool EnoughDirectDamage()
        {
            return Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked && DirectAllowed(c))
                .Sum(c => Math.Max(0, c.GetAttackPower())) >= Enemy.LifePoints;
        }

        private bool ShadowLethal(bool clear = false)
        {
            // This free-chain offer can precede the idle planner. A Bao
            // returns in the End Phase, too late to make the visible attack.
            if (Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1 ||
                Enemy.GetMonsterCount() != (clear ? 1 : 0) || Enemy.LifePoints <= 0 ||
                Duel.MainPhase != null && !Duel.MainPhase.CanBattlePhase && !_responding && !AI.SelectingEffectYn)
                return false;
            return EnoughDirectDamage();
        }

        // If Sequence lost its materials, the spent Links can make Shadow.
        // Recover Fusion with Phantom and replace the restricted Zirconia
        // with a fresh attacker. If Veiler is the last card, Fusion must
        // reach the graveyard again to pay for Shadow's discard.
        private bool ShadowAfterSequence(bool linking)
        {
            if (Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || Duel.CurrentChain.Count != 0 ||
                AI.SelectingEffectYn || _lifetime.IsCancellationRequested || _allNoDirect || _gemOnly ||
                !_uses.Contains(Sequence * 16) || _uses.Contains(CardId.Shadow * 16) ||
                Enemy.GetMonsterCount() != 1 || Enemy.Hand.Count != 0 || Enemy.GetSpellCount() != 0 ||
                Enemy.LifePoints <= 0 || DrawTax(includeFuwalos: true) ||
                Bot.GetMonsterCount() != (linking ? 3 : 2) ||
                Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || DefaultCheckWhetherCardIdIsNegated(CardId.Shadow))
                return false;
            var rock = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Zirconia && _noDirect.Contains(c));
            bool light = Hand(CardId.EffectVeiler);
            var sera = Bot.ExtraDeck.FirstOrDefault(c => c.Id == CardId.Seraphinite);
            var fusion = Bot.Hand.FirstOrDefault(c => c.Id == CardId.Fusion);
            Table t = ReadTable();
            if (rock == null || rock.CurrentCode != rock.Id || t.Wall <= rock.GetAttackPower() ||
                light && (sera == null || sera.Data == null || t.FreeSpells == 0) || t.Redirect ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Fusion)) return false;
            bool recover = !t.NoBanish && !Bot.HasInSpellZone(CardId.Necrovalley, true, true) &&
                !Enemy.HasInMonstersZone(CardId.ChaosHunter, true, false, true);
            if (light && Bot.Hand.Count(c => c.Id != CardId.Fusion) < 2 && (!recover || t.RedirectSpells)) return false;
            if (linking)
            {
                if (!Field(Sequence) || !Field(CardId.Phantom) || Card.Data == null ||
                    t.Zone(true, false, Sequence, CardId.Phantom) < 0)
                    return false;
                if (fusion == null && recover)
                    fusion = Bot.Graveyard.FirstOrDefault(c => c.Id == CardId.Fusion && Duel.MainPhase.ActivableCards.Contains(c));
                if (!light) return fusion != null && ShadowPressure(Card.Data.Attack, rock);
                if (Card.Data.Attack + sera.Data.Attack < t.EnemyLife) return false;
            }
            else if (!light || !Grave(Sequence) || !Bot.GetFaceupMonsters().Any(c => c.Id == CardId.Shadow && !c.IsDisabled() &&
                c.IsAttack() && !c.Attacked && c.GetAttackPower() + sera.Data.Attack >= t.EnemyLife)) return false;
            return fusion != null && !DefaultCheckWhetherSpellActivateWillBeNegated(fusion);
        }

        // Without Veiler, spend the recovered Fusion itself. Only Shadow
        // can attack directly now. Leave either body in range for follow-up.
        private bool ShadowPressure(int attack, ClientCard rock)
        {
            return rock != null && rock.IsAttack() && !rock.Attacked && attack > 0 &&
                Enemy.LifePoints <= attack + Math.Min(attack, rock.GetAttackPower());
        }

        private bool ShadowClear(bool choosing = false)
        {
            if (!_uses.Contains(Sequence * 16) || !Grave(Sequence) || !Field(CardId.Shadow)) return false;
            if (Field(CardId.Seraphinite)) return BattleWall() > 0 && ShadowLethal(true);
            // The option prompt follows the discard, so Fusion has already left the hand.
            if (!choosing && !Hand(CardId.Fusion) || Hand(CardId.EffectVeiler) ||
                Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || _allNoDirect ||
                Enemy.GetMonsterCount() != 1 || Enemy.Hand.Count != 0 || Enemy.GetSpellCount() != 0 ||
                Enemy.LifePoints <= 0 || Bot.GetMonsterCount() != 2) return false;
            var rock = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Zirconia && _noDirect.Contains(c));
            var shadow = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Shadow && c.IsAttack() &&
                !c.Attacked && DirectAllowed(c) && !DefaultCheckWhetherCardIsNegated(c));
            return shadow != null && ShadowPressure(shadow.GetAttackPower(), rock) && BattleWall() > rock.GetAttackPower();
        }

        private bool ShadowRevival(ClientCard shadow)
        {
            const int necrovalley = 47355498, chaosHunter = 97940434;
            if (resolvedEffectIdList.Contains(_CardId.ArtifactLancea) ||
                Bot.HasInSpellZone(_CardId.ImperialIronWall, true, true) ||
                Enemy.HasInSpellZone(_CardId.ImperialIronWall, true, true) ||
                Enemy.HasInMonstersZone(chaosHunter, true, false, true) ||
                Enemy.HasInSpellZone(necrovalley, true, true) || Bot.HasInSpellZone(necrovalley, true, true))
                return false;
            int blocked = 0;
            foreach (var source in _sealed)
                if (Enemy.MonsterZone.Contains(source.Key) && source.Key.IsFaceup()) blocked |= source.Value;
            // Only a main-zone A Bao frees one of the five revival slots.
            for (int i = 0; i < 5; i++)
            {
                var body = Bot.MonsterZone[i];
                if ((blocked & (1 << i)) == 0 && (body == null || body == shadow && body.Id == CardId.Shadow))
                    return true;
            }
            return false;
        }

        private bool StopDeepForest()
        {
            // I:P into S:P removes Forest too late to stop the search.
            // Shadow can destroy it first when I:P already has its partner.
            bool masquerena = Field(CardId.Masquerena);
            bool ash = Hand(CardId.AshBlossomJoyousSpring);
            if (masquerena ? Grave(Sequence) || !Hand(CardId.Fusion) || ash : Bot.Hand.Count != 1 || !ash) return false;
            if (Duel.Player != 1 || Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2 ||
                !Respond() || Duel.CurrentChainInfo.Count != 1 || Duel.NegatedChainIndexList.Contains(1) ||
                Card.Location != CardLocation.MonsterZone || !Card.IsFaceup() || Index(Card.Id, ActivateDescription) != 0 ||
                _uses.Contains(CardId.Shadow * 16) || Bot.HasInSpellZone(_CardId.SkillDrain, true, true) ||
                Bot.HasInSpellZone(_CardId.ImperialOrder, true, true)) return false;
            var forest = Enemy.GetFieldSpellCard();
            var link = Duel.CurrentChainInfo[0];
            if (masquerena && !(Field(CardId.Crystal) && Grave(CardId.Tract)))
            {
                // In the Crystal opener Sequence is back on the field. Check
                // the offered I:P now and take only the materials offered later.
                if (link != _forestLink || AI.SelectingEffectYn || link.ActivateDescription < 0 ||
                    ActivateDescription != Util.GetStringId(CardId.Shadow, 0) || !Grave(CardId.Crystal) ||
                    !Field(Caesar) || !Field(CardId.Rose) || !Bot.HasInExtra(CardId.LittleKnight) ||
                    !Bot.GetFaceupMonsters().Any(c => c.Id == Sequence && c.HasType(CardType.Effect)) ||
                    ReadTable().Zone(true, false, Sequence, CardId.Masquerena) < 0) return false;
            }
            return Enemy.GetMonsterCount() == 0 && Enemy.GetSpellCount() == 1 &&
                forest != null && forest.IsFaceup() && link.ActivatePlayer == 1 && link.RelatedCard == forest &&
                link.ActivateLocation == CardLocation.SpellZone && link.IsActivateCode(CardId.DeepForest) &&
                Index(CardId.DeepForest, link.ActivateDescription) == 0 && !DefaultCheckWhetherCardIsNegated(forest) &&
                ShadowEffect();
        }

        private bool ShadowWipe(bool choosing = false)
        {
            if (Duel.Player != 1 || Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2 ||
                Duel.CurrentChainInfo.Count != (choosing ? 2 : 1) || Duel.NegatedChainIndexList.Contains(1))
                return false;
            var spell = Duel.CurrentChainInfo[0];
            if (spell.ActivatePlayer != 1 || spell.ActivateLocation != CardLocation.SpellZone ||
                !spell.IsActivateCode(_CardId.DarkHole, _CardId.Raigeki) ||
                infiniteImpermanenceNegatedColumns.Contains(4 - spell.ActivateSequence)) return false;
            if (!choosing) return spell.RelatedCard != null && spell.RelatedCard.IsFaceup() &&
                !DefaultCheckWhetherCardIsNegated(spell.RelatedCard);

            // The discard and option prompts arrive after Shadow has joined the chain.
            var reply = Duel.CurrentChainInfo[1];
            return reply.ActivatePlayer == 0 && reply.ActivateLocation == CardLocation.MonsterZone &&
                reply.IsActivateCode(CardId.Shadow) && Index(CardId.Shadow, reply.ActivateDescription) == 0;
        }

        private bool ShadowEscape()
        {
            // Banish Shadow until the End Phase and let the revived monster take the hit.
            return ShadowWipe() && CanReviveWithShadow(Card);
        }

        private bool CanReviveWithShadow(ClientCard shadow)
        {
            if (_gemOnly || !ShadowRevival(shadow)) return false;
            if (Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                c.IsCode(_CardId.ImperialOrder, _CardId.SkillDrain, CardId.VanitysEmptiness)) ||
                Bot.GetFaceupMonsters().Concat(Enemy.GetFaceupMonsters()).Any(c => !c.IsDisabled() &&
                c.IsCode(CardId.FossilDyna, CardId.VanitysFiend, CardId.Kristya))) return false;
            return Bot.Graveyard.Any(c => c.IsMonster() && c.IsCanRevive() && c.HasAttribute(CardAttribute.Light | CardAttribute.Dark));
        }

        private bool ShadowEffect()
        {
            if (!Ready()) return false;
            if (Duel.Phase == DuelPhase.Standby)
            {
                // A redraw can give a hand effect a chance to remove our attackers.
                if (Duel.Player == 0 && Duel.Turn > 1 && Duel.CurrentChain.Count == 0 &&
                    Card.Location == CardLocation.MonsterZone && Enemy.Hand.Count > 0 && !EnemyBoard() &&
                    // The Standby draw is Shadow's only phase trigger. Its yes/no prompt can omit the description.
                    (Index(Card.Id, ActivateDescription) == 1 || AI.SelectingEffectYn && ActivateDescription == -1) &&
                    Enemy.LifePoints > 0 && EnoughDirectDamage())
                    return false;
                return Bot.Deck.Count > Bot.Graveyard.Where(c => c.IsMonster()).Select(c => c.Race).Distinct().Count();
            }
            if (Duel.Player == 1)
                return Duel.LastChainPlayer != 0 && Bot.Hand.Count > 0 && (HasLastingTarget() ||
                    Card.Location == CardLocation.MonsterZone && Index(Card.Id, ActivateDescription) == 0 &&
                    !_uses.Contains(CardId.Shadow * 16) && ShadowEscape()) && Payment(CardId.Shadow);
            // The first offer after the Normal Summon can be a chain prompt.
            // Its candidate and description supersede the earlier idle menu.
            if (ActivateDescription == Util.GetStringId(CardId.Shadow, 0) &&
                (MirrorMainPhase() || ShadowBeforeIllusion()))
            {
                // Armadillo and Nepyrim can add a card before Shadow is offered.
                // Recheck the discard after the search or its interruption.
                var normal = _normalUsed ? RevivalAttacker(Bot.GetFaceupMonsters()) : null;
                var discard = _normalUsed ? RevivalDiscard(Bot.Hand) : SpareRevivalDiscard();
                var target = Duel.CurrentChain.Count == 0 ? MirrorRevival(Card, normal, discard, withoutNormal: !_normalUsed)
                    : GraveNepyrim();
                if (target != null && discard != null && (!_normalUsed || Bot.Hand.Count == 1 || Bot.Hand.Count == 2 &&
                    normal.IsCode(CardId.Armadillo, CardId.Nepyrim) && _uses.Contains(normal.Id * 16)))
                {
                    _mirrorShadow = Card;
                    _mirrorDiscard = discard;
                    _mirrorTarget = target;
                    return Payment(CardId.Shadow);
                }
            }
            if (Duel.CurrentChain.Count == 0 && Bot.Hand.Count > 0 && Card.Location == CardLocation.MonsterZone &&
                Index(Card.Id, ActivateDescription) == 0 && !_uses.Contains(CardId.Shadow * 16) && ShadowClear())
                return Payment(CardId.Shadow);
            if (Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2 ||
                Duel.CurrentChain.Count != 0 || !Hand(CardId.Fusion) || ShadowLethal() || !ShadowRevival(Card)) return false;
            return (Field(CardId.Masquerena) && Grave(Sequence) || Grave(CardId.Nepyrim) ||
                Grave(CardId.Crystal) || Grave(CardId.Hollow)) && Payment(CardId.Shadow);
        }

        private bool CopySeraphinite()
        {
            // In this Extra Deck only Seraphinite has an eligible level.
            // Copying is optional and its banish lowers Master's own ATK.
            if (Card.Location != CardLocation.MonsterZone || Index(Card.Id, ActivateDescription) != 0 ||
                !Ready() || _serSpent || Field(CardId.Seraphinite) || !_normalUsed ||
                !Bot.Hand.Any(c => c.IsCode(CardId.Armadillo, CardId.Nepyrim, CardId.Crystal)) ||
                !Bot.MonsterZone.Take(5).Any(c => c == null) ||
                Duel.Phase == DuelPhase.Main1 && Duel.Turn > 1 && Enemy.GetMonsterCount() == 0 &&
                Card.IsAttack() && Card.Attack >= Enemy.LifePoints) return false;
            ClientCard copy = Bot.Graveyard.FirstOrDefault(c => c.Id == CardId.Seraphinite && c.CurrentCode == c.Id &&
                c.Level > 0 && c.Level <= 7 && c.HasType(CardType.Fusion));
            if (copy == null) return false;
            AI.SelectCard(copy);
            return true;
        }

        // A stopped redraw still leaves Shadow's attack. Keep Hollowcore
        // for battle unless Impermanence also threatens our backrow.
        private bool SaveHollowForBattle()
        {
            if (Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Standby ||
                Duel.CurrentChainInfo.Count != 2 || Duel.SolvingChainIndex != 0 || Enemy.GetMonsterCount() != 0 ||
                Enemy.LifePoints <= 0 || !Enemy.GetSpells().Any(c => c.IsFacedown()) ||
                Bot.GetSpells().Any(c => c.IsFaceup())) return false;
            var draw = Duel.CurrentChainInfo[0];
            var reply = Duel.CurrentChainInfo[1];
            if (draw.ActivatePlayer != 0 || !draw.IsActivateCode(CardId.Shadow) ||
                draw.ActivateLocation != CardLocation.MonsterZone || draw.ActivateDescription != Util.GetStringId(CardId.Shadow, 1) ||
                reply.ActivatePlayer != 1 || reply.RelatedCard == null || reply.RelatedCard != Duel.GetCurrentChainCard())
                return false;
            if (reply.IsActivateCode(CardId.InfiniteImpermanence))
            {
                int column = reply.ActivateSequence;
                if (reply.ActivateLocation != CardLocation.SpellZone || reply.ActivateDescription != 0 ||
                    column < 0 || column > 4 || Enemy.SpellZone[column] != reply.RelatedCard || !reply.RelatedCard.IsFaceup() ||
                    Bot.SpellZone[4 - column] != null || reply.Targets.Count != 1 || reply.Targets[0] != draw.RelatedCard)
                    return false;
            }
            else if (!reply.IsActivateCode(CardId.AshBlossomJoyousSpring) || reply.ActivateLocation != CardLocation.Hand)
                return false;
            var attackers = Bot.GetFaceupMonsters();
            return attackers.Count == 4 && attackers.Contains(draw.RelatedCard) && attackers.Any(c => c.Id == CardId.Rose) &&
                attackers.All(c => c.IsAttack() && !c.Attacked && DirectAllowed(c)) && EnoughDirectDamage();
        }

        private bool HollowEffect()
        {
            if (Card.Location == CardLocation.Grave)
                return Respond() && Ready() && !ExpendableBackrow() && !ProtectedMindMirrorForce() && !SaveHollowForBattle() &&
                    Bot.GetFaceupMonsters().Any(c => FusionBody(c.Id)) &&
                    Bot.Graveyard.Count(c => c != Card && Knight(c.Id)) >= 2 && Payment(CardId.Hollow);
            if (Card.Location != CardLocation.Hand || Field(CardId.Hollow)) return false;
            AI.SelectCard(!Grave(CardId.Fusion) ? CardId.Fusion : CardId.Garnet, CardId.Garnet, CardId.Fusion);
            return true;
        }

        // Against a board, spend both bodies only for an immediate battle
        // upgrade. The Fusion can attack a monster, but cannot attack directly.
        private int PhantomBattleFusion(int wall, bool lady = true, bool rock = true)
        {
            if (wall <= 0 || Duel.Turn <= 1 || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase) return 0;
            foreach (int id in new[] { CardId.Rose, CardId.Zirconia, CardId.Seraphinite })
                if ((id != CardId.Rose || lady) && (id != CardId.Zirconia || rock) &&
                    Bot.ExtraDeck.Any(c => c.Id == id && c.Data != null && c.Data.Attack > wall)) return id;
            return 0;
        }

        private bool PhantomBattle(Table t, int partner, bool lady)
        {
            if (t.Original.Any(c => c.CanAttack && c.Attack > t.Wall) ||
                DefaultCheckWhetherNumber41IsActive() ||
                Enemy.GetFaceupMonsters().Any(c => !c.IsDisabled() &&
                    c.IsCode(CardId.FossilDyna, CardId.VanitysFiend, CardId.Kristya)) ||
                Enemy.GetSpells().Concat(Bot.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                    c.IsCode(CardId.Necrovalley, CardId.VanitysEmptiness, _CardId.SkillDrain))) return false;
            return PhantomBattleFusion(t.Wall, lady, partner != CardId.Nepyrim) != 0;
        }

        private bool CanRecoverPhantom(int partner)
        {
            if (_stop || _lifetime.IsCancellationRequested || Duel.Player != 0 || Duel.MainPhase == null ||
                Duel.CurrentChain.Count != 0 || AI.SelectingEffectYn ||
                !Bot.HasInExtra(CardId.Phantom) || Field(CardId.Phantom) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Phantom) || DrawTax(includeFuwalos: true)) return false;
            Table t = ReadTable();
            bool board = EnemyBoard();
            if (!board && t.Search && t.Open(CardId.Phantom) && t.Deck.Any(Knight)) return true;
            if (!CanRecyclePhantom(partner == CardId.Nepyrim ? 2 : 1) || !t.Open(CardId.Phantom, 1) ||
                !t.Redirect && Bot.HasInSpellZone(CardId.Necrovalley, true, true)) return false;
            // Crystal Rose reverts to a LIGHT Rock when it leaves the
            // field. Nepyrim needs another Knight to act as Lady's Fairy.
            bool lady = partner != CardId.Crystal || t.Grave.Concat(t.Removed).Any(id => Knight(id) && GemMonster(id));
            if (board) return PhantomBattle(t, partner, lady);
            return lady && t.Extra.Contains(CardId.Rose) || t.Extra.Contains(CardId.Seraphinite) ||
                partner != CardId.Nepyrim && t.Extra.Contains(CardId.Zirconia);
        }

        private bool PhantomExtension()
        {
            bool duplicate = Hand(CardId.Nepyrim);
            if (ActivateDescription != Util.GetStringId(CardId.Nepyrim, 1) || Card.Location != CardLocation.MonsterZone ||
                Bot.GetMonsterCount() != 1 || (duplicate ? !EnemyBoard() : !Hand(CardId.Lazuli)) ||
                _uses.Contains(CardId.Nepyrim * 16 + 1) || Card.CurrentCode != CardId.Nepyrim ||
                Bot.Hand.Any(c => c.IsCode(CardId.Armadillo, CardId.Hollow, CardId.Quartz, CardId.Garnet)) ||
                !CanRecoverPhantom(Hand(CardId.Lazuli) ? CardId.Lazuli : CardId.Nepyrim)) return false;
            Table t = ReadTable();
            return t.Space > 0 && t.Active(CardId.Nepyrim) && t.Zone(true, false, CardId.Nepyrim) >= 0;
        }

        private bool NepyrimEffect()
        {
            if (Card.Location == CardLocation.Grave)
                return Bot.Hand.Any(c => !c.IsCode(CardId.Dispersion, CardId.Armadillo));
            if (AI.SelectingEffectYn || ActivateDescription == Util.GetStringId(CardId.Nepyrim, 0))
                return Ready() && DefaultCheckWhetherBotCanSearch();
            return Ready() && (Hand(CardId.Armadillo) || Hand(CardId.Nepyrim) && Field(CardId.Armadillo) || Hand(CardId.Garnet) && !Hand(CardId.Dispersion) && !Field(CardId.Phantom)
                || PhantomExtension());
        }

        private bool MakePhantom()
        {
            if (Field(CardId.Phantom)) return false;
            if (Bot.GetFaceupMonsters().Any(c => c.Id == CardId.Crystal && (c == _copy || Knight(c.CurrentCode))) &&
                Spend(CardId.Hollow, CardId.Crystal)) return true;
            if (Spend(CardId.Hollow, CardId.Nepyrim)) return true;
            return Spend(CardId.Hollow, CardId.Armadillo) || Spend(CardId.Hollow, CardId.Nepyrim) || Spend(CardId.Armadillo, CardId.Nepyrim)
                || Spend(CardId.Garnet, CardId.Hollow) || Spend(CardId.Quartz, CardId.Nepyrim) || Spend(CardId.Garnet, CardId.Nepyrim)
                || RecoverWithPhantom();
        }

        private bool RecoverWithPhantom()
        {
            if (_lifetime.IsCancellationRequested || !Field(CardId.Nepyrim)) return false;
            var bodies = Bot.GetFaceupMonsters().Where(c => c.CurrentCode == c.Id).ToList();
            var nepyrim = bodies.FirstOrDefault(c => c.Id == CardId.Nepyrim);
            var partner = bodies.FirstOrDefault(c => c.Id == CardId.Lazuli) ??
                bodies.FirstOrDefault(c => c != nepyrim && c.Id == CardId.Nepyrim);
            if (partner == null && !DefaultCheckWhetherBotCanSearch())
                partner = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Crystal &&
                    (c == _copy || Knight(c.CurrentCode)));
            if (nepyrim == null || partner == null || !CanRecoverPhantom(partner.Id)) return false;
            AI.SelectMaterials(new[] { partner, nepyrim });
            return true;
        }

        // Without a spare Gem or backrow removal, put Nepyrim beside
        // Quartz before making Lady. Phantom would otherwise recycle the
        // only Hollowcore that can protect the board next turn.
        private bool MoonBeforePhantom()
        {
            var menu = Duel.MainPhase;
            if (Duel.Player != 0 || Duel.Turn != 1 || Duel.Phase != DuelPhase.Main1 || menu == null ||
                Duel.CurrentChain.Count != 0 || _stop || _lifetime.IsCancellationRequested || !Bot.DeckTrackingActive ||
                Card.Location != CardLocation.Extra || !menu.SpecialSummonableCards.Contains(Card) ||
                !Bot.ExtraDeck.Contains(Card) || Hand(CardId.HarpiesFeatherDuster) ||
                Bot.Hand.Any(c => GemMonster(c.Id) || c.Id == CardId.Crystal) ||
                !Field(CardId.Seraphinite) || !CanRecyclePhantom(1)) return false;

            var field = Bot.GetFaceupMonsters();
            var phantom = field.FirstOrDefault(c => c.Id == CardId.Phantom && c.Sequence >= 5 && !c.IsDisabled());
            if (phantom == null || !menu.ActivableCards.Select((c, i) => c == phantom && i < menu.ActivableDescs.Count &&
                menu.ActivableDescs[i] == Util.GetStringId(CardId.Phantom, 1)).Any(offered => offered)) return false;
            var t = ReadTable();
            if (!t.CanLink || t.Redirect || t.DeckLock || t.Tax || t.Space < 1 || !t.Shield ||
                !t.Open(CardId.Phantom, 1) || !t.Extra.Contains(CardId.Rose) ||
                !t.Open(Requiem) || t.RequiemSummoned || !t.Open(Crimson) || !t.Open(Engraver, 2) ||
                !t.Deck.Contains(Crimson) || !t.Deck.Contains(Engraver) ||
                !t.Extra.Contains(Sequence) || !t.Extra.Contains(Lacrima) ||
                t.Grave.Count(id => id == CardId.Dispersion) < 2 || !t.Grave.Contains(CardId.Quartz) ||
                t.Grave.Concat(t.Removed).Count(id => Knight(id) && GemMonster(id)) != 2 ||
                new[] { CardId.Phantom, CardId.Hollow, Requiem, Crimson, Engraver }
                    .Any(DefaultCheckWhetherCardIdIsNegated)) return false;

            // Vacate both arrows so Lady can leave a linked zone for Sequence.
            int linked = phantom.GetLinkedZones() & Zones.MainMonsterZones & ~t.Sealed;
            var pair = field.Where(c => c.Sequence >= 0 && (linked & (1 << c.Sequence)) != 0 &&
                c.CurrentCode == c.Id && c.HasType(CardType.Effect)).ToList();
            var armadillo = pair.FirstOrDefault(c => c.Id == CardId.Armadillo);
            var nepyrim = pair.FirstOrDefault(c => c.Id == CardId.Nepyrim && c.HasRace(CardRace.Fairy));
            if (armadillo == null || nepyrim == null || field.Count(c => c.Id == CardId.Nepyrim) < 2) return false;
            AI.SelectMaterials(new[] { armadillo, nepyrim });
            return true;
        }

        private bool PhantomEffect()
        {
            if (!Ready()) return false;
            if (AI.SelectingEffectYn || ActivateDescription == Util.GetStringId(CardId.Phantom, 0))
                return DefaultCheckWhetherBotCanSearch();
            return CanRecyclePhantom(0);
        }

        private bool CanRecyclePhantom(int spentNepyrim)
        {
            // Before linking, check only the bodies that would remain on the field.
            if (Field(CardId.Sprind) && Field(CardId.Rose)) return false;
            if (Field(CardId.Quartz) && Bot.GetFaceupMonsters().Count(c => c.Id == CardId.Nepyrim) > spentNepyrim)
                return false;
            if (Field(CardId.Rose) && !Field(Caesar)) return false;
            return Bot.LifePoints > 1000 && !(Hand(CardId.Dispersion) && Grave(CardId.Fusion));
        }

        // Keep Phantom and its recovered attacker when Dispersion would
        // spend them for the same ATK or an unused extra normal.
        private bool PreservePhantomPair()
        {
            return Duel.Player == 0 && !DefaultCheckWhetherBotCanSearch() && !Grave(CardId.Fusion) &&
                Bot.GetMonsterCount() == 2 && Field(CardId.Phantom) &&
                (Field(CardId.Rose) || Field(CardId.Zirconia) ||
                    Bot.GetFaceupMonsters().Any(c => c.Id == CardId.Master && _noDirect.Contains(c))) &&
                !Bot.Hand.Any(c => GemMonster(c.Id) || c.IsCode(CardId.Crystal, CardId.Lurrie, Crimson, Engraver)) &&
                (_dispersionSearch || !Bot.Banished.Any(c => c.IsFaceup() && GemMonster(c.CurrentCode) && !c.IsExtraCard()));
        }

        private int DispersionFinisher()
        {
            if (Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null ||
                !Duel.MainPhase.CanBattlePhase) return 0;
            if (Enemy.GetMonsterCount() != 0)
            {
                int wall = BattleWall();
                return wall > 0 && Field(CardId.Rose) && Bot.GetFaceupMonsters().All(c => c.GetAttackPower() <= wall) &&
                    PhantomBattleFusion(wall) == CardId.Zirconia ? CardId.Zirconia : 0;
            }
            if (_allNoDirect || Enemy.LifePoints <= 0) return 0;
            // A new Fusion made with Dispersion can attack directly. Keep
            // Phantom for the second attack when Veiler supplies the LIGHT.
            int damage = Bot.GetFaceupMonsters().Where(c => c.Id == CardId.Phantom && c.IsAttack() &&
                !c.Attacked && DirectAllowed(c)).Sum(c => Math.Max(0, c.GetAttackPower()));
            if (Hand(CardId.EffectVeiler) && Bot.ExtraDeck.Any(c => c.Id == CardId.Seraphinite &&
                c.Data != null && damage + c.Data.Attack >= Enemy.LifePoints)) return CardId.Seraphinite;
            return Bot.ExtraDeck.Any(c => c.Id == CardId.Zirconia && c.Data != null && c.Data.Attack >= Enemy.LifePoints)
                ? CardId.Zirconia : 0;
        }

        private bool DispersionEffect()
        {
            return Ready() && (!PreservePhantomPair() || DispersionFinisher() != 0);
        }

        // Without LP for Phantom, Dispersion can fuse the same pair directly.
        // Keep Seraphinite if she wins the battle or has another normal to use.
        private ClientCard DispersionBattleTarget(IList<ClientCard> cards)
        {
            var link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || !link.IsActivateCode(CardId.Dispersion) ||
                link.ActivateLocation != CardLocation.SpellZone ||
                Bot.LifePoints > 1000 || DefaultCheckWhetherBotCanSearch() || Grave(CardId.Fusion)) return null;
            // Nepyrim supplies Lady's Fairy on the field or after returning
            // to hand. Only Lazuli supplies a Rock for Zirconia.
            var starters = Bot.Hand.Where(c => GemMonster(c.Id) || c.IsCode(CardId.Crystal, CardId.Lurrie, Crimson)).ToList();
            if (starters.Any(c => !c.IsCode(CardId.Nepyrim, CardId.Lazuli, CardId.Garnet))) return null;
            bool onField = Bot.GetMonsterCount() == 1 && Field(CardId.Nepyrim) && starters.Count == 1;
            bool returned = link == _returnedNepyrim && Bot.GetMonsterCount() == 0 && starters.Count == 2 &&
                starters.Any(c => c.Id == CardId.Nepyrim);
            if (!onField && !returned) return null;
            int wall = BattleWall();
            if (Bot.ExtraDeck.Any(c => c.Id == CardId.Seraphinite && c.Data != null && c.Data.Attack > wall) ||
                Bot.GetFaceupMonsters().Any(c => c.IsAttack() && !c.Attacked && c.GetAttackPower() > wall)) return null;
            var offered = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Extra).ToList();
            int body = PhantomBattleFusion(wall, offered.Any(c => c.Id == CardId.Rose), Hand(CardId.Lazuli));
            return body == 0 ? null : offered.FirstOrDefault(c => c.Id == body);
        }

        private bool PreserveAttackBoard()
        {
            if (Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null ||
                !Duel.MainPhase.CanBattlePhase) return false;
            var attackers = Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked &&
                Knight(c.CurrentCode) && c.Attack > 0 && (Enemy.GetMonsterCount() != 0 || DirectAllowed(c))).ToList();
            int power = attackers.Sum(c => c.GetAttackPower());
            if (Card.Location == CardLocation.Grave)
            {
                if (!attackers.Any(c => c.Id == CardId.Master && !c.IsDisabled())) return false;
                // The recovery cost removes 100 ATK per live Master.
                int reduced = power - 100 * attackers.Count(c => c.Id == CardId.Master && !c.IsDisabled());
                return Enemy.GetMonsterCount() == 0 && power >= Enemy.LifePoints && reduced < Enemy.LifePoints ||
                    !Hand(CardId.Hollow) && !Hand(CardId.Nepyrim) && !Field(CardId.Shadow);
            }
            if (attackers.Count < 2 || Bot.Hand.Any(c => c.IsMonster() && Knight(c.CurrentCode))) return false;
            int ceiling = 2900 + (Bot.Graveyard.Count(c => GemMonster(c.Id)) + 3) * 100;
            if (Enemy.GetFaceupMonsters().Any(c => c.GetDefensePower() >= attackers.Max(a => a.GetAttackPower()) &&
                c.GetDefensePower() < ceiling)) return false;
            return power > ceiling;
        }

        // A stopped Phantom can strand two Link-2s after Sequence and
        // Sprind have resolved. Keep their ordinary continuations first.
        private bool StrandedPhantom()
        {
            return Duel.Player == 0 && Duel.MainPhase != null && Duel.CurrentChain.Count == 0 &&
                (Duel.Turn == 1 && Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2) &&
                !_lifetime.IsCancellationRequested && !_stop && !AI.SelectingEffectYn &&
                !_gemOnly && !DrawTax(includeFuwalos: true) &&
                !Field(CardId.Shadow) && !Field(CardId.Masquerena) && !Field(Caesar) &&
                Field(CardId.Sprind) && Field(Sequence) && _uses.Contains(Sequence * 16) &&
                Bot.GetFaceupMonsters().Any(c => c.Id == CardId.Phantom && c.IsDisabled());
        }

        private bool RestoreLady()
        {
            // Fusion uses the two cards in hand. A face-up Fusion also
            // restores Hollowcore's graveyard interaction.
            return Card.Location == CardLocation.Hand && Ready() && StrandedPhantom() &&
                !Field(CardId.Rose) && Bot.HasInExtra(CardId.Rose) && ReadTable().Space > 0 &&
                !DefaultCheckWhetherSpellActivateWillBeNegated(Card) && Hand(CardId.Nepyrim) &&
                Bot.Hand.Count(c => c.IsCode(CardId.Nepyrim, CardId.Quartz, CardId.Garnet, CardId.Lazuli)) >= 2;
        }

        private bool FinishShadow()
        {
            // Do not spend the newly summoned Sprind. Sequence supplies
            // the required Fiend and both spent Links contribute two.
            return StrandedPhantom() && Field(CardId.Rose) && Bot.Hand.Count > 0 &&
                Spend(Sequence, CardId.Phantom);
        }

        // Moon sends the Rock and Knight for Phantom. Zirconia attacks the
        // blocker after Lacrima lowers its ATK, leaving four direct attacks.
        private bool MoonFinish(Table t, ClientCard target)
        {
            if (!Bot.DeckTrackingActive || Duel.Phase != DuelPhase.Main1 || !Duel.MainPhase.CanBattlePhase ||
                t.EnemyHand != 0 || Enemy.GetSpellCount() != 0 || !target.IsAttack() || t.Wall != target.Attack ||
                t.EnemyLife <= 0 || t.Redirect || t.DeckLock || t.Space < 2 || !CanRecyclePhantom(0) ||
                !t.EffectBody(CardId.Hollow) || t.Zone(true, false, CardId.Armadillo, CardId.Hollow) < 0 ||
                !t.Open(CardId.Phantom, 1) || !t.Open(Engraver, 2) || !t.Deck.Contains(Engraver) ||
                !t.Deck.Contains(Crimson) || !t.Extra.Contains(CardId.Zirconia) ||
                Bot.HasInSpellZone(CardId.Necrovalley, true, true)) return false;
            var phantom = t.Original.FirstOrDefault(c => c.Id == CardId.Phantom && c.Slot >= 5 && c.CanAttack && !c.Disabled);
            if (phantom == null || new[] { Requiem, Sequence, Lacrima }.Any(id => !t.Extra.Contains(id) || !t.Open(id)) ||
                !t.Open(Crimson) || new[] { CardId.Phantom, Requiem, Crimson, Engraver, Sequence, Lacrima }
                    .Any(DefaultCheckWhetherCardIdIsNegated)) return false;

            var bodies = new[] { CardId.Zirconia, Sequence, Lacrima, Engraver }.Select(YGOSharp.OCGWrapper.NamedCard.Get).ToList();
            int weakened = target.Attack - 600;
            return bodies.All(c => c != null) && bodies[0].Attack > weakened &&
                phantom.Attack + bodies.Sum(c => c.Attack) - weakened >= t.EnemyLife;
        }

        private bool LacrimaLethal(Table t)
        {
            // Before overlaying Caesar, recheck actual ATK and positions.
            // The recycled Zirconia can only hit the opposing monster.
            if (t.EnemyCount != 1 || t.EnemyLife <= 0 || t.Wall <= 0 || !Field(Lacrima) || !Field(Engraver) ||
                !Field(Sequence) || !Field(CardId.Phantom) || !Enemy.GetFaceupMonsters().Any(c => c.IsAttack())) return false;
            var zirconia = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Zirconia &&
                _noDirect.Contains(c) && c.IsAttack() && !c.Attacked);
            return zirconia != null && zirconia.GetAttackPower() > t.Wall &&
                zirconia.GetAttackPower() - t.Wall + t.Original.Where(c => c.CanAttack).Sum(c => c.Attack) >= t.EnemyLife;
        }

        private bool ClearPhantomBlocker()
        {
            if (Duel.Player != 0 || Duel.Turn <= 1 || Duel.MainPhase == null || Duel.CurrentChain.Count != 0 ||
                Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2 || AI.SelectingEffectYn ||
                _lifetime.IsCancellationRequested || _stop || _gemOnly || DrawTax(includeFuwalos: true) ||
                !Duel.MainPhase.SpecialSummonableCards.Contains(Card) ||
                Bot.GetMonsterCount() != 3 || !Field(CardId.Phantom) || !Field(CardId.Armadillo) || !Field(CardId.Hollow) ||
                Enemy.GetMonsterCount() != 1 || Duel.MainPhase.ActivableCards.Any(c => c.Id == CardId.Phantom) ||
                Bot.Hand.Any(c => GemMonster(c.Id) || c.IsCode(CardId.Fusion, CardId.Dispersion, CardId.Brilliant))) return false;

            var target = Enemy.GetFaceupMonsters().FirstOrDefault();
            if (target == null || target.IsShouldNotBeTarget() || target.IsShouldNotBeMonsterTarget() ||
                !target.IsDisabled() && target.Id == CardId.ChaosHunter ||
                Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true))
                return false;

            // Armadillo cannot supply the third Knight for Master. Keep
            // ordinary combat and Zirconia ahead of S:P's direct attack lock.
            int wall = target.GetDefensePower();
            Table t = ReadTable();
            if (!t.EffectBody(CardId.Phantom) || !t.EffectBody(CardId.Armadillo) ||
                t.Original.Any(c => c.Attack >= wall) ||
                Bot.ExtraDeck.Any(c => c.Id == CardId.Zirconia && c.Data != null && c.Data.Attack >= wall)) return false;
            if (Card.Id == Moon) return MoonFinish(t, target) && Spend(CardId.Armadillo, CardId.Hollow);

            // Phantom enables the banish and can then pay for Fusion.
            // Hollowcore plus a LIGHT in hand can restore the negate via Seraphinite.
            return !t.NoBanish && t.Open(CardId.LittleKnight) && !DefaultCheckWhetherCardIdIsNegated(CardId.LittleKnight) &&
                t.Zone(true, false, CardId.Phantom, CardId.Armadillo) >= 0 && Spend(CardId.Phantom, CardId.Armadillo);
        }

        private bool RecoverForShadow()
        {
            // After setting our traps, recover a discard for Shadow's next
            // turn. Its quick effect can already have been used this turn.
            var menu = Duel.MainPhase;
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main2 || menu == null || !menu.CanEndPhase ||
                _responding || AI.SelectingEffectYn || Duel.CurrentChain.Count != 0 || _lifetime.IsCancellationRequested ||
                Card.Location != CardLocation.Grave || Index(Card.Id, ActivateDescription) != 1 ||
                !menu.ActivableCards.Contains(Card) || !Bot.Graveyard.Contains(Card) || Card.IsDisabled() || !Ready() ||
                Bot.Hand.Count != 0 || EnemyBoard() || Field(CardId.Master) || Grave(CardId.Crystal)) return false;
            if (!Bot.GetFaceupMonsters().Any(c => c.Id == CardId.Shadow && !DefaultCheckWhetherCardIsNegated(c)) ||
                resolvedEffectIdList.Contains(_CardId.ArtifactLancea) ||
                Bot.GetSpells().Any(c => c.IsFaceup() && !c.IsDisabled() &&
                    c.IsCode(_CardId.ImperialIronWall, CardId.Necrovalley, _CardId.SkillDrain))) return false;
            var costs = Bot.Graveyard.Where(RecyclableKnight).ToList();
            if (costs.Count != 1 || costs[0].Id != CardId.Rose) return false;
            AI.SelectCard(costs[0]);
            return true;
        }

        private bool CrimsonAfterIllusion()
        {
            return _normalUsed && !_serSpent && !_mirrorRedrawNegated && !_gemOnly && !_allNoDirect &&
                _uses.Contains(CardId.Shadow * 16) && _uses.Contains(CardId.Shadow * 16 + 1) &&
                _uses.Contains(Crimson * 16) && _uses.Contains(CardId.Nepyrim * 16) &&
                _uses.Contains(Lacrima * 16 + 1) && Enemy.HasInGraveyard(CardId.MindMirrorForce);
        }

        // If Dispersion was stopped after the bounce, the returned Nepyrim
        // and Crimson can still make Seraphinite from hand with regular Fusion.
        private bool FusionAfterIllusion()
        {
            if (!_crimsonDispersionNegated || !CrimsonAfterIllusion() || !MirrorMainPhase() || !EngraverRecoveryWindow() ||
                ActivateDescription != Util.GetStringId(CardId.Fusion, 1) || !Bot.Graveyard.Contains(Card) ||
                !CanKeepSpell(Card) || Hand(CardId.Fusion) || !Grave(CardId.Lazuli) || Bot.GetMonsterCount() != 0 ||
                !Hand(CardId.Nepyrim) || !Hand(Crimson) || !Hand(CardId.InfiniteImpermanence) ||
                !Bot.HasInExtra(CardId.Seraphinite) || DefaultCheckWhetherCardIdIsNegated(CardId.Nepyrim) ||
                DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand)) return false;
            var menu = Duel.MainPhase;
            if (!menu.ActivableCards.Where((c, i) => c == Card && menu.ActivableDescs[i] == ActivateDescription).Any() ||
                !menu.ActivableCards.Where((c, i) => c.Id == Engraver && Bot.Graveyard.Contains(c) && !c.IsDisabled() &&
                    menu.ActivableDescs[i] == Util.GetStringId(Engraver, 2)).Any()) return false;
            var t = ReadTable();
            if (t.Space < 3 || t.NoBanish || t.Redirect || t.RedirectSpells ||
                !t.Open(CardId.Nepyrim, 2) || !t.Open(Engraver, 2)) return false;
            var bodies = new[] { CardId.Seraphinite, CardId.Nepyrim, Engraver }.Select(YGOSharp.OCGWrapper.NamedCard.Get).ToList();
            return bodies.All(c => c != null) && bodies.Sum(c => c.Attack) >= Enemy.LifePoints;
        }

        private bool FusionEffect()
        {
            if (Card.Location == CardLocation.Hand && Field(CardId.Shadow) && Ready() && ShadowAfterSequence(false))
                return true;
            if (PreserveAttackBoard()) return false;
            if (Card.Location != CardLocation.Grave)
                return !Field(CardId.Shadow) && !Field(Caesar) && !Field(CardId.Masquerena) && !Field(CardId.Sprind) &&
                    (Bot.Hand.Count(c => c.IsCode(CardId.Garnet, CardId.Hollow, CardId.Nepyrim, CardId.Quartz, CardId.Lazuli)) >= 2 || !Field(CardId.Phantom));
            if (FusionAfterIllusion())
            {
                AI.SelectCard(Bot.Graveyard.First(c => c.Id == CardId.Lazuli));
                return true;
            }
            // Fusion's recovery has no once-per-turn limit. Only spend
            // Zirconia if the two attacks still win after destruction.
            if (Bot.Hand.Count == 0 && Grave(CardId.Zirconia) && Duel.CurrentChain.Count == 0 &&
                !_uses.Contains(CardId.Shadow * 16) && ShadowClear() && Ready() &&
                Bot.HasInMonstersZone(CardId.Shadow, notDisabled: true, faceUp: true) &&
                !Bot.HasInSpellZone(CardId.Necrovalley, true, true) && !Enemy.HasInSpellZone(CardId.Necrovalley, true, true))
            {
                AI.SelectCard(CardId.Zirconia);
                return true;
            }
            if (Grave(CardId.Hollow) && Bot.GetFaceupMonsters().Any(c => FusionBody(c.Id)) &&
                !_uses.Contains(CardId.Hollow * 16 + 1) && Bot.Graveyard.Count(c => Knight(c.Id)) <= 3) return false;
            if (Grave(CardId.Phantom) && !Hand(CardId.Fusion))
            {
                AI.SelectCard(CardId.Phantom);
                return true;
            }
            if (Hand(CardId.Dispersion) || Hand(CardId.Fusion) || (!Grave(CardId.Garnet) && !Grave(CardId.Nepyrim) && !Grave(CardId.Quartz)
                && !(Field(CardId.Masquerena) && Grave(CardId.Seraphinite)))) return false;
            if (KeepNepyrimForQuartz())
                AI.SelectCard(CardId.Garnet, CardId.Seraphinite, CardId.Nepyrim, CardId.Quartz, CardId.Lazuli);
            else
                AI.SelectCard(CardId.Garnet, CardId.Nepyrim, CardId.Quartz, CardId.Seraphinite, CardId.Lazuli);
            return true;
        }

        private bool KeepNepyrimForQuartz()
        {
            // Quartz and Veiler make a new Seraphinite. Return Nepyrim for
            // the extra Normal Summon instead of recycling the spent Fusion.
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2 ||
                CurrentTiming != -1 || ActivateDescription != Util.GetStringId(CardId.Fusion, 1) ||
                !_normalUsed || _serSpent || !Hand(CardId.Quartz) || !Hand(CardId.EffectVeiler) ||
                !Grave(CardId.Seraphinite) || !Bot.HasInExtra(CardId.Seraphinite) ||
                Bot.Graveyard.Count(c => c.Id == CardId.Nepyrim) != 1 || _uses.Contains(CardId.Quartz * 16 + 1) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Quartz) || DefaultCheckWhetherCardIdIsNegated(CardId.Seraphinite) ||
                !CanKeepSpell(Card) || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand))
                return false;
            if (Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                c.IsCode(_CardId.SkillDrain, CardId.SoulDrain, CardId.Necrovalley, CardId.VanitysEmptiness))) return false;
            var table = ReadTable();
            return table.Space >= 2 && !table.NoBanish && !table.Redirect && !table.RedirectSpells;
        }

        public override int OnSelectOption(IList<int> options)
        {
            int destroy = options.IndexOf(Util.GetStringId(CardId.Shadow, 2));
            int revive = options.IndexOf(Util.GetStringId(CardId.Shadow, 3));
            if (destroy >= 0 && ShadowClear(true)) return destroy;
            if (revive >= 0 && ShadowWipe(true)) return revive;
            if (revive >= 0)
            {
                // A prompt before OnChaining still belongs to the accepted
                // Shadow. After announcement use the actual activating card.
                var shadow = _pending == CardId.Shadow
                    ? _mirrorShadow ?? Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Shadow)
                    : Duel.GetCurrentChainCard();
                if (destroy < 0 || ShadowRevival(shadow) && (Duel.Player == 0 ||
                    Field(CardId.Masquerena) && Grave(Sequence) && Bot.HasInExtra(CardId.LittleKnight))) return revive;
            }
            if (destroy >= 0) return destroy;
            int choice = _mode == 0 ? (!_dispersionFusion && (_dispersionSearch || Grave(CardId.Fusion)) ? 1 : 2) : _mode;
            foreach (int candidate in new[] { choice, 3 - choice })
            {
                int option = options.IndexOf(Util.GetStringId(CardId.Dispersion, candidate));
                if (option < 0) continue;
                _mode = candidate;
                return option;
            }
            return base.OnSelectOption(options);
        }

        private bool MirrorNormal(ClientCard card, bool allowFairies)
        {
            if (allowFairies && !Hand(CardId.Armadillo) && !Hand(CardId.Garnet))
                return card.IsCode(CardId.Nepyrim, CardId.Quartz);
            return card.IsCode(CardId.Garnet, CardId.Armadillo);
        }

        private int MirrorDamage(out int highest)
        {
            highest = 0;
            if (Duel.Player != 0 || Duel.Turn <= 1 || _allNoDirect || Enemy.GetMonsterCount() != 0 ||
                !Enemy.GetSpells().Any(c => c.IsFacedown()) || !Enemy.HasInGraveyard(CardId.MindMirrorForce) ||
                _uses.Contains(Lacrima * 16 + 1) || DefaultCheckWhetherCardIdIsNegated(Lacrima) ||
                DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Overlay) ||
                Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                    c.IsCode(CardId.SoulDrain, CardId.Necrovalley))) return 0;
            var bodies = Bot.GetFaceupMonsters();
            var caesar = bodies.FirstOrDefault(c => c.Id == Caesar && c.IsAttack() && !c.Attacked &&
                DirectAllowed(c) && c.Overlays.Contains(Lacrima));
            if (caesar == null || !caesar.Overlays.Contains(Engraver) &&
                !Bot.Graveyard.Any(c => c.HasRace(CardRace.Fiend) && c.HasAttribute(CardAttribute.Light))) return 0;

            // Direct attacks go from lowest ATK to highest. Mind Mirror Force
            // can stop any tied highest attacker, releasing Lacrima for 1200.
            highest = bodies.Max(c => c.Attack);
            if (caesar.Attack != highest) return 0;
            return 1200 + bodies.Where(c => c.IsAttack() && !c.Attacked && DirectAllowed(c) &&
                c.Attack < caesar.Attack).Sum(c => Math.Max(0, c.GetAttackPower()));
        }

        private ClientCard MirrorAttacker(IEnumerable<ClientCard> offered, bool standby, bool allowFairies)
        {
            if (_normalUsed || !Bot.MonsterZone.Take(5).Any(c => c == null)) return null;
            int highest;
            int damage = MirrorDamage(out highest);
            if (damage == 0 || damage >= Enemy.LifePoints) return null;
            // A freshly drawn monster can still show zero ATK in hand. Recheck
            // the damage gap at the actual summon offer after the spell chain.
            return offered.Where(c => c.Controller == 0 && c.Location == CardLocation.Hand && Bot.Hand.Contains(c) &&
                MirrorNormal(c, allowFairies) && c.Data != null && c.Data.Attack < highest &&
                (standby || damage + c.Data.Attack >= Enemy.LifePoints)).OrderByDescending(c => c.Data.Attack).FirstOrDefault();
        }

        private bool MirrorShadowLink(ChainInfo link)
        {
            return _mirrorShadow != null && link != null && link.ActivatePlayer == 0 &&
                link.ActivateLocation == CardLocation.MonsterZone && link.RelatedCard == _mirrorShadow &&
                link.IsActivateCode(CardId.Shadow) && link.ActivateDescription == Util.GetStringId(CardId.Shadow, 0);
        }

        private bool MirrorMainPhase()
        {
            return Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase != null &&
                Duel.MainPhase.CanBattlePhase && Duel.CurrentChain.Count == 0 && !AI.SelectingEffectYn &&
                !_lifetime.IsCancellationRequested;
        }

        // Quartz can finish without opening another search window.
        private static readonly int[] RevivalAttackers = { CardId.Garnet, CardId.Armadillo, CardId.Quartz, CardId.Nepyrim, Crimson };

        private static ClientCard RevivalAttacker(IList<ClientCard> cards)
        {
            return Prefer(cards, 1, 1, RevivalAttackers)?.FirstOrDefault() ?? cards.FirstOrDefault(c => c.Id == CardId.Lazuli);
        }

        private static ClientCard RevivalDiscard(IList<ClientCard> cards)
        {
            return Prefer(cards, 1, 1, CardId.Hollow, CardId.Lazuli, CardId.EffectVeiler,
                CardId.InfiniteImpermanence, CardId.AshBlossomJoyousSpring)?.FirstOrDefault();
        }

        private ClientCard SpareRevivalDiscard()
        {
            // Keep the post-summon line separate, even when its attacker
            // remains on the field next turn. Compare only current idle offers.
            var menu = Duel.MainPhase;
            if (CurrentTiming != -1 || !menu.ActivableCards.Where((c, i) => c == Card &&
                menu.ActivableDescs[i] == ActivateDescription).Any() ||
                Bot.GetFaceupMonsters().Any(c => c.IsCode(RevivalAttackers)) ||
                !Bot.Hand.All(c => c.IsCode(CardId.EffectVeiler, CardId.InfiniteImpermanence,
                    CardId.AshBlossomJoyousSpring, CardId.Lazuli, Engraver) || _mirrorRedrawNegated &&
                    (c.Id == CardId.Hollow || c.Id == CardId.Fusion && Grave(CardId.Fusion)))) return null;
            if (!_mirrorRedrawNegated && Hand(Engraver))
                return Bot.Hand.Count == 2 ? Bot.Hand.First(c => c.Id == Engraver) : null;

            // Revive the discarded Hollowcore or pay a duplicate Fusion.
            // Keep Engraver for a later search if the attack is interrupted.
            var cost = Prefer(Bot.Hand, 1, 1, CardId.Hollow, CardId.Fusion);
            if (cost != null) return cost[0];

            // Keep Veiler as a separate interruption if Impermanence is set.
            if (Hand(CardId.InfiniteImpermanence) &&
                Bot.GetSpells().Any(c => c.Id == CardId.InfiniteImpermanence && c.IsFacedown()))
                return Bot.Hand.First(c => c.Id == CardId.InfiniteImpermanence);
            return RevivalDiscard(Bot.Hand);
        }

        private ClientCard CoveringNormal(int damage, int highest)
        {
            if (_normalUsed || damage <= 0 || damage >= Enemy.LifePoints ||
                !Bot.MonsterZone.Take(5).Any(c => c == null)) return null;
            return Duel.MainPhase.SummonableCards.Where(c => c.Controller == 0 && c.Location == CardLocation.Hand &&
                Bot.Hand.Contains(c) && c.Data != null && c.Data.Level <= 4 && c.Data.Attack < highest &&
                damage + c.Data.Attack >= Enemy.LifePoints).OrderByDescending(c => c.Data.Attack).FirstOrDefault();
        }

        private ClientCard GraveNepyrim()
        {
            return Bot.Graveyard.FirstOrDefault(c => c.Id == CardId.Nepyrim && c.IsCanRevive() &&
                c.HasAttribute(CardAttribute.Light | CardAttribute.Dark));
        }

        // Revive before Illusion can return the field. Nepyrim can then
        // search Dispersion on the next chain, even if it returns to hand.
        private bool ShadowBeforeIllusion()
        {
            var links = Duel.CurrentChainInfo;
            if (!_normalUsed || _dispersionFusion || _allNoDirect || Enemy.LifePoints <= 1200 ||
                Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase ||
                Duel.CurrentChain.Count != 3 || links.Count != 3 || Duel.SolvingChainIndex != 0 ||
                Duel.NegatedChainIndexList.Count != 0 || AI.SelectingEffectYn || _lifetime.IsCancellationRequested)
                return false;
            var crimson = links[0];
            var spell = links[1];
            var caesar = links[2];
            if (crimson.ActivatePlayer != 0 || crimson.ActivateLocation != CardLocation.MonsterZone ||
                !crimson.IsActivateCode(Crimson) || crimson.ActivateDescription != Util.GetStringId(Crimson, 0) ||
                spell.ActivatePlayer != 1 || spell.ActivateLocation != CardLocation.SpellZone ||
                !spell.IsActivateCode(CardId.IllusionOfTheWinterRavenWitch) ||
                spell.ActivateDescription != Util.GetStringId(CardId.IllusionOfTheWinterRavenWitch, 0) ||
                caesar.ActivatePlayer != 0 || caesar.ActivateLocation != CardLocation.MonsterZone ||
                !caesar.IsActivateCode(Caesar) || caesar.ActivateDescription != Util.GetStringId(Caesar, 0) ||
                DefaultCheckWhetherCardIsNegated(caesar.RelatedCard) ||
                !caesar.RelatedCard.Overlays.Contains(Engraver)) return false;

            // Both recoveries need Dispersion and Hollowcore after the bounce.
            if (Enemy.GetMonsterCount() != 0 || !Enemy.HasInGraveyard(CardId.MindMirrorForce) ||
                GraveRecoveryBlocked() || DefaultCheckWhetherCardIsNegated(Card) ||
                Bot.Hand.Count != 1 || Hand(CardId.Hollow) || !Bot.MonsterZone.Take(5).Contains(Card) ||
                !CanReviveWithShadow(Card) || !Grave(Lacrima) || !Grave(Sequence) || !Grave(CardId.Fusion) ||
                !Field(CardId.Rose) || !Searchable(CardId.Dispersion) || !Bot.HasInDeck(CardId.Hollow) ||
                !Bot.GetSpells().Any(c => c.Id == CardId.InfiniteImpermanence && c.IsFacedown())) return false;
            var t = ReadTable();
            if (t.NoBanish || t.Redirect || t.RedirectSpells || t.Grave.Count(Knight) < 2 ||
                !t.Open(CardId.Shadow) || !t.Open(CardId.Nepyrim) || !t.Open(CardId.Nepyrim, 2) ||
                !t.Open(CardId.Hollow, 1) || !t.Open(Engraver, 2) || !t.Open(Lacrima, 1) ||
                new[] { CardId.Nepyrim, CardId.Hollow, Engraver, Lacrima }.Any(DefaultCheckWhetherCardIdIsNegated))
                return false;
            if (_mirrorRedrawNegated)
                return RoseDamage() + 600 >= Enemy.LifePoints;

            // Crimson sends Engraver. Lacrima can return it before Nepyrim
            // searches. Seraphinite then gives Crimson a second Normal Summon
            // and Requiem replaces it with the other copy from the Deck.
            if (t.Open(CardId.Shadow, 1) || _serSpent || !Hand(CardId.Lazuli) || !t.Active(Crimson) ||
                !t.CanLink || t.DeckLock || !t.Open(Requiem) || !Bot.HasInExtra(CardId.Seraphinite) ||
                !Bot.HasInDeck(Crimson) || !Bot.HasInDeck(Engraver) || !Bot.HasInDeck(CardId.Nepyrim) ||
                !CanPlayMirrorSpell() || new[] { Crimson, Requiem, CardId.Seraphinite }.Any(DefaultCheckWhetherCardIdIsNegated))
                return false;
            var bodies = new[] { Crimson, CardId.Nepyrim, Engraver, CardId.Seraphinite }
                .Select(YGOSharp.OCGWrapper.NamedCard.Get).ToList();
            return bodies.All(c => c != null) && bodies.Sum(c => c.Attack) + 1200 >= Enemy.LifePoints;
        }

        // Trade a tied highest attacker for one that can strike before Caesar.
        // Only spend Shadow if the normal summon plus Lacrima falls short.
        private ClientCard MirrorRevival(ClientCard shadow, ClientCard normal, ClientCard discard, bool withoutNormal = false)
        {
            if (shadow == null || shadow.Id != CardId.Shadow || !Bot.MonsterZone.Take(5).Contains(shadow) ||
                !shadow.IsFaceup() || !shadow.IsAttack() || shadow.Attacked || !DirectAllowed(shadow) ||
                DefaultCheckWhetherCardIsNegated(shadow) || _uses.Contains(CardId.Shadow * 16) ||
                discard == null || !Bot.Hand.Contains(discard) || !CanReviveWithShadow(shadow) ||
                // Lazuli usually pays for Nepyrim. Only count its attack with a separate Hollowcore.
                !withoutNormal && (normal == null || normal == discard || normal.Data == null ||
                    !normal.IsCode(RevivalAttackers) && !(normal.Id == CardId.Lazuli && discard.Id == CardId.Hollow)) ||
                discard.Id == CardId.Hollow && DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand))
                return null;

            // Without Hollowcore, use a Nepyrim already in the graveyard.
            // Engraver can then spend Sequence to return as a second attacker.
            var target = discard.Id == CardId.Hollow ? discard : null;
            if (target == null) target = GraveNepyrim();
            int highest;
            int damage = MirrorDamage(out highest);
            if (damage == 0 || shadow.Attack != highest || target == null || target.Data == null ||
                target.Data.Attack >= highest) return null;
            if (withoutNormal)
            {
                if (CoveringNormal(damage, highest) != null) return null;
                if (discard.Id == Engraver)
                    return !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand) &&
                        EngraverClosesGap(discard, damage + target.Data.Attack, highest) ? target : null;
            }
            else if (_normalUsed)
            {
                if (normal.Location != CardLocation.MonsterZone || !normal.IsAttack() || normal.Attacked ||
                    !DirectAllowed(normal) || normal.Attack >= highest) return null;
            }
            else
            {
                if (!Bot.Hand.Contains(normal) || normal.Data.Attack >= highest ||
                    !Bot.MonsterZone.Take(5).Any(c => c == null)) return null;
                damage += normal.Data.Attack;
            }
            // Keep the direct finish for Garnet plus Hollowcore. Other pairs
            // can leave the last damage to Lacrima if Mirror stops Caesar.
            bool direct = !withoutNormal && normal.Id == CardId.Garnet && target.Id == CardId.Hollow;
            int finish = damage + target.Data.Attack - (direct ? 1200 : 0);
            return damage < Enemy.LifePoints && finish >= Enemy.LifePoints ? target : null;
        }

        private static readonly int[] DeckKnights = { CardId.Hollow, CardId.Garnet, CardId.Quartz, CardId.Nepyrim };

        // A disabled Shadow can still attack. Consume the searching Normal
        // Summon for a Fusion stronger than all four other attackers.
        private bool FinishAfterImperm(ClientCard material, int fusion)
        {
            return material != null && material.Data != null && material.CurrentCode == material.Id &&
                !DefaultCheckWhetherCardIsNegated(material) &&
                FusionCoversMirror(material, fusion, _normalUsed ? 0 : material.Data.Attack);
        }

        private bool FusionCoversMirror(ClientCard material, int fusion, int extraAttack)
        {
            if (!_mirrorRedrawNegated || _mirrorSpellNegated || _dispersionFusion) return false;
            var target = Bot.ExtraDeck.FirstOrDefault(c => c.Id == fusion);
            var bodies = Bot.GetFaceupMonsters();
            if (target == null || target.Data == null || bodies.Any(c => c.Attack >= target.Data.Attack) ||
                !bodies.Any(c => c.Id == CardId.Shadow && c.IsDisabled() && c.IsAttack() && !c.Attacked &&
                    DirectAllowed(c))) return false;
            int highest;
            int damage = MirrorDamage(out highest);
            return damage > 0 && damage + extraAttack < Enemy.LifePoints &&
                bodies.Where(c => c != material && c.IsAttack() && !c.Attacked && DirectAllowed(c))
                    .Sum(c => Math.Max(0, c.GetAttackPower())) >= Enemy.LifePoints;
        }

        private bool MasterAfterImperm(ClientCard nepyrim)
        {
            return Grave(CardId.Fusion) && Bot.GetCardCountInDeck(CardId.Hollow) >= 2 &&
                !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck) &&
                FinishAfterImperm(nepyrim, CardId.Master);
        }

        private bool RecoverForArmadillo()
        {
            var menu = Duel.MainPhase;
            var table = ReadTable();
            return (_normalUsed || table.Space > 0) && !Hand(CardId.Fusion) &&
                (Grave(CardId.Seraphinite) || Grave(CardId.Nepyrim)) &&
                !table.NoBanish && !GraveRecoveryBlocked() &&
                menu.ActivableCards.Where((c, i) => c.Id == CardId.Fusion && Bot.Graveyard.Contains(c) &&
                    menu.ActivableDescs[i] == Util.GetStringId(CardId.Fusion, 1) && CanKeepSpell(c)).Any();
        }

        private bool FusionBeforeMirror()
        {
            if (!_normalUsed || !MirrorMainPhase() || CurrentTiming != -1 || !_uses.Contains(CardId.Armadillo * 16) ||
                !Hand(CardId.Nepyrim) || !CanKeepSpell(Card) || !Duel.MainPhase.ActivableCards.Where((c, i) =>
                    c == Card && Duel.MainPhase.ActivableDescs[i] == ActivateDescription).Any()) return false;
            var rock = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Armadillo);
            if (!FinishAfterImperm(rock, CardId.Zirconia)) return false;
            if (Bot.Graveyard.Contains(Card) && ActivateDescription == Util.GetStringId(CardId.Fusion, 1) &&
                RecoverForArmadillo())
            {
                AI.SelectCard(CardId.Seraphinite, CardId.Nepyrim);
                return true;
            }
            if (!Bot.Hand.Contains(Card) || ActivateDescription != Util.GetStringId(CardId.Fusion, 0)) return false;
            _impermFusion = Card;
            return true;
        }

        // A higher-ATK Fusion lets every current attacker swing before Mirror
        // can respond. Prefer Armadillo plus one Deck Knight for Zirconia.
        // Otherwise use a Knight that can also attack after a Normal Summon
        // if Dispersion is negated. Two Deck Knights complete Master Diamond.
        private ClientCard MirrorMaterial(IEnumerable<ClientCard> offered)
        {
            if (_normalUsed)
            {
                var nepyrim = Bot.GetFaceupMonsters().FirstOrDefault(c => c.Id == CardId.Nepyrim);
                return _uses.Contains(CardId.Nepyrim * 16) && MasterAfterImperm(nepyrim) ? nepyrim : null;
            }
            bool rock = Hand(CardId.Armadillo);
            if (_dispersionFusion || !Grave(CardId.Fusion) || Bot.GetCardCountInDeck(DeckKnights) < (rock ? 1 : 2) ||
                DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck) || !EnoughDirectDamage())
                return null;
            var fusion = Bot.ExtraDeck.FirstOrDefault(c => c.Id == (rock ? CardId.Zirconia : CardId.Master));
            if (fusion == null || fusion.Data == null || Bot.GetFaceupMonsters().Any(c => c.Attack >= fusion.Data.Attack))
                return null;
            return MirrorAttacker(rock ? offered.Where(c => c.Id == CardId.Armadillo) : offered, true, allowFairies: true);
        }

        private bool SeraphiniteAfterRedraw()
        {
            if (!_mirrorRedrawNegated || _mirrorSpellNegated || _normalUsed || _dispersionFusion ||
                CurrentTiming != -1 || !Grave(CardId.Fusion) || !Bot.HasInDeck(CardId.Nepyrim) ||
                !Bot.HasInDeck(CardId.Hollow) || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck) ||
                Bot.Hand.Any(c => c.IsCode(RevivalAttackers)) || ReadTable().Space == 0) return false;

            // Both materials can come from the Deck. Count only direct hits
            // below Caesar, without relying on Lacrima after Mirror.
            int highest;
            int damage = MirrorDamage(out highest);
            var seraphinite = Bot.ExtraDeck.FirstOrDefault(c => c.Id == CardId.Seraphinite);
            return damage > 0 && damage < Enemy.LifePoints && CoveringNormal(damage, highest) == null &&
                seraphinite != null && seraphinite.Data != null && seraphinite.Data.Attack < highest &&
                damage - 1200 + seraphinite.Data.Attack >= Enemy.LifePoints;
        }

        // Sequence pays for Engraver. Keep Caesar's other material for
        // Lacrima if Mirror stops the highest attacker.
        private bool EngraverClosesGap(ClientCard engraver, int damage, int highest)
        {
            return !_normalUsed && !_mirrorRedrawNegated && !_gemOnly && _uses.Contains(CardId.Shadow * 16 + 1) &&
                !_uses.Contains(Engraver * 16 + 2) && !DefaultCheckWhetherCardIdIsNegated(Engraver) &&
                !Field(Engraver) && Grave(Sequence) && engraver.Data != null && engraver.Data.Attack < highest &&
                damage > 0 && damage < Enemy.LifePoints && damage + engraver.Data.Attack >= Enemy.LifePoints &&
                Bot.GetFaceupMonsters().Any(c => c.Id == Caesar && c.Overlays.Contains(Engraver) &&
                    c.Overlays.Contains(Lacrima)) && ReadTable().Space > 0;
        }

        private static readonly int[] SmithNormals =
        {
            CardId.EffectVeiler, CardId.Lazuli, CardId.Lurrie, CardId.AshBlossomJoyousSpring
        };

        private bool EmptyAfterSearch()
        {
            return _mirrorSearchNegated && !_normalUsed && Bot.Hand.Count == 0;
        }

        private bool MoonPartnerSpent()
        {
            return _normalUsed && Field(CardId.LittleKnight) && SmithNormals.Any(Grave) ||
                EmptyAfterSearch() && Grave(CardId.LittleKnight);
        }

        // A disabled Shadow ties Caesar. Pair it with a Normal Summon or,
        // after losing the last spell, S:P. Count only the remaining attacks.
        private bool SmithAfterImperm()
        {
            bool useLittleKnight = EmptyAfterSearch();
            if (!_mirrorRedrawNegated || (_mirrorSpellNegated && !useLittleKnight) ||
                _gemOnly || _requiemSummoned || !MirrorMainPhase() || !Bot.DeckTrackingActive ||
                (Card.Id != Requiem && !Field(CardId.LittleKnight)) || !Field(CardId.Rose) ||
                Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) ||
                GraveRecoveryBlocked() || DrawTax(includeFuwalos: true) || Hand(CardId.HarpiesFeatherDuster) ||
                Bot.Hand.Any(c => c.IsCode(RevivalAttackers))) return false;
            int highest;
            int damage = MirrorDamage(out highest);
            if (damage <= 0 || damage >= Enemy.LifePoints) return false;
            var t = ReadTable();
            if (!t.CanLink || t.Redirect || t.DeckLock || !t.Open(Requiem) || !t.Open(Crimson) ||
                !t.Open(Engraver, 2) || !t.Deck.Contains(Crimson) || !t.Deck.Contains(Engraver) ||
                DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck) ||
                new[] { Requiem, Crimson, Engraver }.Any(DefaultCheckWhetherCardIdIsNegated)) return false;
            bool normal = Type == ExecutorType.Summon;
            if (normal)
            {
                if (_normalUsed || t.Space == 0 || !Bot.Hand.Contains(Card) ||
                    !Duel.MainPhase.SummonableCards.Contains(Card) || CoveringNormal(damage, highest) != null ||
                    !Duel.MainPhase.SpecialSummonableCards.Any(c => c.Id == Moon && Bot.ExtraDeck.Contains(c)))
                    return false;
            }
            else if ((!_normalUsed && !useLittleKnight) || !Bot.ExtraDeck.Contains(Card) ||
                !Duel.MainPhase.SpecialSummonableCards.Contains(Card)) return false;

            int[] materials;
            if (Card.Id == Requiem)
            {
                var moon = t.Original.FirstOrDefault(c => c.Id == Moon && c.CanAttack && c.Attack < highest);
                if (moon == null || !Grave(CardId.Shadow) || !MoonPartnerSpent() ||
                    (moon.Race & (int)CardRace.Fiend) == 0 || (moon.Attribute & (int)CardAttribute.Light) == 0)
                    return false;
                damage -= moon.Attack;
                materials = new[] { Moon };
            }
            else
            {
                if (!t.Extra.Contains(Moon) || !t.Original.Any(c => c.Id == CardId.Shadow && c.Disabled &&
                    c.Attack == highest && c.Has(CardType.Effect))) return false;
                if (normal) materials = new[] { CardId.Shadow };
                else
                {
                    var partner = t.Original.FirstOrDefault(c => c.Slot < 5 && c.Has(CardType.Effect) &&
                        c.Attack < highest && (useLittleKnight ? c.Id == CardId.LittleKnight : SmithNormals.Contains(c.Id)));
                    if (partner == null) return false;
                    // MirrorDamage included this attack before the Link Summon.
                    if (partner.CanAttack) damage -= partner.Attack;
                    materials = new[] { partner.Id, CardId.Shadow };
                }
            }
            // The partner vacates its slot. Requiem tributes itself before
            // Crimson arrives, leaving room for Engraver as well.
            if (t.Zone(true, false, materials) < 0 ||
                t.Space + t.Original.Count(c => c.Slot < 5 && materials.Contains(c.Id)) < 2) return false;
            var crimson = YGOSharp.OCGWrapper.NamedCard.Get(Crimson);
            var engraver = YGOSharp.OCGWrapper.NamedCard.Get(Engraver);
            return crimson != null && engraver != null && crimson.Attack < highest && engraver.Attack < highest &&
                damage + crimson.Attack < Enemy.LifePoints &&
                damage + crimson.Attack + engraver.Attack >= Enemy.LifePoints && (normal || Spend(materials));
        }

        private bool EngraverBeforeMirror()
        {
            if (!MirrorMainPhase() || CurrentTiming != -1 || ActivateDescription != Util.GetStringId(Engraver, 2) ||
                Card.Location != CardLocation.Grave || !Bot.Graveyard.Contains(Card) || Card.IsDisabled() ||
                !Duel.MainPhase.ActivableCards.Where((c, i) => c == Card &&
                    Duel.MainPhase.ActivableDescs[i] == ActivateDescription).Any()) return false;
            if (_mirrorRedrawNegated && !_gemOnly && _uses.Contains(Requiem * 16) &&
                _uses.Contains(Crimson * 16) && !_uses.Contains(Engraver * 16 + 2) &&
                Grave(Moon) && Grave(Requiem) && Grave(CardId.Shadow) && MoonPartnerSpent() &&
                !Field(Engraver) && !DefaultCheckWhetherCardIsNegated(Card) && Card.Data != null &&
                Field(CardId.Rose) && !GraveRecoveryBlocked() && ReadTable().Space > 0 &&
                Bot.GetFaceupMonsters().Any(c => c.Id == Crimson && c.IsAttack() && !c.Attacked && DirectAllowed(c)))
            {
                int limit;
                int before = MirrorDamage(out limit);
                if (before > 0 && before < Enemy.LifePoints && Card.Data.Attack < limit &&
                    before + Card.Data.Attack >= Enemy.LifePoints)
                {
                    AI.SelectCard(Bot.Graveyard.First(c => c.Id == Moon));
                    AI.SelectPosition(CardPosition.FaceUpAttack);
                    return true;
                }
            }
            if (!_uses.Contains(CardId.Shadow * 16) || Field(CardId.Shadow) ||
                !Bot.GetFaceupMonsters().Any(c => c.Id == CardId.Nepyrim && c.IsAttack() && !c.Attacked && DirectAllowed(c)))
                return false;
            if (_crimsonDispersionNegated && CrimsonAfterIllusion() && EngraverRecoveryWindow() && Grave(Crimson) &&
                Grave(CardId.Fusion) && Card.Data != null && _uses.Contains(CardId.Nepyrim * 16 + 2))
            {
                var t = ReadTable();
                int attacks = t.Original.Where(c => c.CanAttack).Sum(c => c.Attack);
                if (t.Space > 0 && t.Open(Engraver, 2) && t.Original.Count == 2 &&
                    t.Original.Any(c => c.CanAttack && c.Id == CardId.Seraphinite) &&
                    attacks < Enemy.LifePoints && attacks + Card.Data.Attack >= Enemy.LifePoints)
                {
                    AI.SelectCard(Bot.Graveyard.First(c => c.Id == Crimson));
                    AI.SelectPosition(CardPosition.FaceUpAttack);
                    return true;
                }
            }
            int highest;
            int damage = MirrorDamage(out highest);
            if (!EngraverClosesGap(Card, damage, highest)) return false;
            AI.SelectCard(Bot.Graveyard.First(c => c.Id == Sequence));
            AI.SelectPosition(CardPosition.FaceUpAttack);
            return true;
        }

        private bool EngraverAfterRedraw()
        {
            if (!_dispersionFusion || !MirrorMainPhase() || !EngraverRecoveryWindow() ||
                ActivateDescription != Util.GetStringId(Engraver, 2) || !Bot.Graveyard.Contains(Card) ||
                Card.IsDisabled() || Card.Data == null || !Duel.MainPhase.ActivableCards.Where((c, i) => c == Card &&
                    Duel.MainPhase.ActivableDescs[i] == ActivateDescription).Any()) return false;
            var t = ReadTable();
            if (t.Space == 0 || !t.Open(Engraver, 2) ||
                !t.Original.Any(c => c.CanAttack && c.Id == CardId.Nepyrim)) return false;

            if (Enemy.HasInGraveyard(CardId.MindMirrorForce))
            {
                int fusion = _mirrorRedrawNegated ? CardId.Rose : CardId.Seraphinite;
                if (!_normalUsed || !t.Shield || DefaultCheckWhetherCardIdIsNegated(CardId.Hollow) ||
                    !t.Original.Any(c => c.CanAttack && c.Id == fusion)) return false;

                // After Shadow revived the first Nepyrim, Dispersion can
                // supply a second. Keep Mirror below its five-card threshold.
                if (!_mirrorRedrawNegated && (_gemOnly || t.Redirect || t.Open(CardId.Shadow, 1) ||
                    t.Open(CardId.Shadow) || t.Open(CardId.Nepyrim, 2) || t.Original.Count != 3 ||
                    t.Original.Count(c => c.CanAttack && c.Id == CardId.Nepyrim) != 2 ||
                    Bot.GetSpells().Any(c => c.IsFaceup()))) return false;
            }
            else
            {
                // With both Normals unused, Nepyrim can instead have revived
                // itself from the Deck materials and searched Fusion.
                bool revived = !_normalUsed && !t.Open(CardId.Nepyrim, 2) && !t.Open(CardId.Nepyrim) &&
                    t.Shield && Hand(CardId.Fusion);
                if (!_mirrorRedrawNegated || !revived && !(_normalUsed && _serSpent) || _gemOnly || t.Redirect || t.Original.Count != 2 ||
                    !t.Original.Any(c => c.CanAttack && c.Id == CardId.Seraphinite) ||
                    Bot.Graveyard.Any(c => c != Card && c.Id != Lacrima && c.HasRace(CardRace.Fiend) &&
                        c.HasAttribute(CardAttribute.Light))) return false;
            }
            int damage = t.Original.Where(c => c.CanAttack).Sum(c => c.Attack);
            return damage < Enemy.LifePoints && damage + Card.Data.Attack >= Enemy.LifePoints;
        }

        private bool EngraverRecoveryWindow()
        {
            return !_allNoDirect && CurrentTiming == -1 &&
                Enemy.GetMonsterCount() == 0 && Enemy.LifePoints > 0 && Enemy.GetSpells().Any(c => c.IsFacedown()) &&
                Grave(Lacrima) && !DefaultCheckWhetherCardIdIsNegated(Engraver) && !GraveRecoveryBlocked();
        }

        private bool GraveRecoveryBlocked()
        {
            return Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                    c.IsCode(CardId.Necrovalley, CardId.SoulDrain, CardId.VanitysEmptiness));
        }

        private bool RoseAfterRedraw()
        {
            // With the Normal Summon spent and our field returned, use the
            // Fairy in hand. Quartz could otherwise recover the very Nepyrim
            // trying to revive itself, leaving no body after its hand payment.
            if (!_mirrorRedrawNegated || !_normalUsed || _dispersionFusion || Bot.GetMonsterCount() != 0 ||
                !EngraverRecoveryWindow() ||
                !Enemy.HasInGraveyard(CardId.MindMirrorForce) || DefaultCheckWhetherCardIdIsNegated(CardId.Hollow) ||
                !Hand(CardId.Nepyrim) || !Bot.Hand.Any(c => c.IsCode(CardId.EffectVeiler, CardId.InfiniteImpermanence)) ||
                !Grave(CardId.Fusion) || !Bot.HasInExtra(CardId.Rose) || !Bot.HasInDeck(CardId.Hollow) ||
                !Duel.MainPhase.ActivableCards.Where((c, i) => c.Id == Engraver && Bot.Graveyard.Contains(c) &&
                    Duel.MainPhase.ActivableDescs[i] == Util.GetStringId(Engraver, 2)).Any()) return false;
            var t = ReadTable();
            if (t.Space < 3 || t.NoBanish || t.Redirect || t.RedirectSpells || t.Grave.Count(Knight) < 2 ||
                !t.Open(CardId.Nepyrim, 2) || !t.Open(Engraver, 2) || !t.Open(CardId.Hollow, 1) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Nepyrim)) return false;
            return RoseDamage() >= Enemy.LifePoints;
        }

        private static int RoseDamage()
        {
            var bodies = new[] { CardId.Rose, CardId.Nepyrim, Engraver }.Select(YGOSharp.OCGWrapper.NamedCard.Get).ToList();
            return bodies.All(c => c != null) ? bodies.Sum(c => c.Attack) : 0;
        }

        // With only Dispersion left, search the Normal Summon. Recheck
        // Armadillo, its search and Fusion recovery on their actual offers.
        private bool SearchArmadilloAfterImperm()
        {
            if (!_mirrorRedrawNegated || _normalUsed || _dispersionSearch || CurrentTiming != -1 ||
                Bot.Hand.Count != 1 || !Bot.DeckTrackingActive || Field(CardId.Armadillo) ||
                _uses.Contains(CardId.Armadillo * 16) || DefaultCheckWhetherCardIdIsNegated(CardId.Armadillo) ||
                Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) ||
                !Searchable(CardId.Armadillo) || !Bot.HasInDeck(CardId.Nepyrim) || !RecoverForArmadillo()) return false;
            var rock = YGOSharp.OCGWrapper.NamedCard.Get(CardId.Armadillo);
            return rock != null && FusionCoversMirror(null, CardId.Zirconia, rock.Attack);
        }

        private bool DispersionBeforeMirror()
        {
            var menu = Duel.MainPhase;
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || menu == null || !menu.CanBattlePhase ||
                Duel.CurrentChain.Count != 0 || AI.SelectingEffectYn || _lifetime.IsCancellationRequested ||
                Card.Location != CardLocation.Hand || !Bot.Hand.Contains(Card) || !menu.ActivableCards.Contains(Card) ||
                ActivateDescription != Util.GetStringId(CardId.Dispersion, 0) || Hand(CardId.HarpiesFeatherDuster) ||
                !CanKeepSpell(Card)) return false;
            int pair = 0, mode = 1;
            if (MirrorMaterial(menu.SummonableCards) == null)
            {
                if (SeraphiniteAfterRedraw()) pair = CardId.Seraphinite;
                else if (RoseAfterRedraw()) pair = CardId.Rose;
                else if (SearchArmadilloAfterImperm()) mode = 2;
                else return false;
            }
            _mirrorPairFusion = pair;
            _mode = mode;
            _mirrorDispersion = Card;
            return true;
        }

        private IList<ClientCard> SelectMirrorFusion(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            var link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || link.ActivateLocation != CardLocation.SpellZone ||
                !link.IsActivateCode(CardId.Dispersion) || link.RelatedCard != _mirrorDispersion ||
                Duel.IsCurrentSolvingChainNegated()) return null;
            if (_mirrorPairFusion != 0)
            {
                bool handFairy = _mirrorPairFusion == CardId.Rose;
                if (hint == HintMsg.SpSummon && min == 1 && max == 1)
                {
                    var target = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Extra &&
                        c.Id == _mirrorPairFusion);
                    if (target == null || !Grave(CardId.Fusion) || !Bot.HasInDeck(CardId.Hollow) ||
                        !(handFairy ? Hand(CardId.Nepyrim) : Bot.HasInDeck(CardId.Nepyrim))) return null;
                    _fusion = link;
                    _firstMaterial = 0;
                    AI.SelectPosition(CardPosition.FaceUpAttack);
                    return new[] { target };
                }
                if (hint != HintMsg.FusionMaterial || _fusion != link) return null;
                if (_mirrorDeckPicks == 2 && min == 0 && cancelable) return new ClientCard[0];
                int count = Math.Max(1, min);
                if (count > max || count + _mirrorDeckPicks > 2) return null;
                var picks = new[] { CardId.Nepyrim, CardId.Hollow }.Where(id => id != _firstMaterial)
                    .Select(id => cards.FirstOrDefault(c => c.Controller == 0 && c.Id == id &&
                        (handFairy && id == CardId.Nepyrim ? c.Location == CardLocation.Hand && Bot.Hand.Contains(c) :
                            c.Location == CardLocation.Deck)))
                    .Where(c => c != null).Take(count).ToList();
                if (picks.Count != count) return null;
                _firstMaterial = picks[0].Id;
                _mirrorDeckPicks += count;
                return picks;
            }
            if (hint == HintMsg.SpSummon && min == 1 && max == 1)
            {
                var material = MirrorMaterial(Bot.Hand);
                if (material == null) return null;
                var target = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Extra &&
                    c.Id == (material.Id == CardId.Armadillo ? CardId.Zirconia : CardId.Master));
                if (target == null) return null;
                if (target.Id == CardId.Master)
                {
                    _mirrorMaster = link;
                    _mirrorMasterMaterial = material;
                }
                else _zirconia = link;
                return new[] { target };
            }
            if (hint == HintMsg.FusionMaterial && link == _mirrorMaster)
            {
                // Deck slots are renumbered between forward offers. Track only
                // how many materials came from each location on this link.
                if (_mirrorMasterMaterial == null && _mirrorDeckPicks == 2 && min == 0 && cancelable)
                    return new ClientCard[0];
                int count = Math.Max(1, min);
                if (count > max) return null;
                var material = cards.FirstOrDefault(c => c == _mirrorMasterMaterial && c.Controller == 0 &&
                    (_normalUsed ? c.Location == CardLocation.MonsterZone && Bot.MonsterZone.Contains(c) &&
                        c.CurrentCode == CardId.Nepyrim && c.IsFaceup() :
                        c.Location == CardLocation.Hand && Bot.Hand.Contains(c)));
                var picks = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Deck &&
                    (_normalUsed ? c.Id == CardId.Hollow : DeckKnights.Contains(c.Id)))
                    .Distinct().OrderBy(c => Array.IndexOf(DeckKnights, c.Id)).Take(2 - _mirrorDeckPicks).ToList();
                if (material != null) picks.Insert(0, material);
                if (picks.Count < count) return null;
                picks = picks.Take(count).ToList();
                if (material != null) _mirrorMasterMaterial = null;
                _mirrorDeckPicks += picks.Count(c => c.Location == CardLocation.Deck);
                return picks;
            }
            if (hint != HintMsg.FusionMaterial || link != _zirconia) return null;
            var rock = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Hand &&
                c.Id == CardId.Armadillo && Bot.Hand.Contains(c));
            var knight = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Deck && DeckKnights.Contains(c.Id))
                .OrderBy(c => Array.IndexOf(DeckKnights, c.Id)).FirstOrDefault();
            return Prefer(new[] { rock, knight }, min, max, CardId.Armadillo, knight == null ? 0 : knight.Id);
        }

        private bool SummonBeforeMirror()
        {
            var menu = Duel.MainPhase;
            // After a stopped redraw even a non-Gem can cover the damage gap
            // without spending Shadow. Keep both spell routes independent.
            if (_mirrorRedrawNegated && !_mirrorSpellNegated && !_normalUsed && MirrorMainPhase() &&
                !Hand(CardId.HarpiesFeatherDuster) && !Hand(CardId.Dispersion))
            {
                int highest;
                int damage = MirrorDamage(out highest);
                var normal = CoveringNormal(damage, highest);
                if (normal != null) return Card == normal;
                if (Card.Id == CardId.Armadillo && Card.Location == CardLocation.Hand && Bot.Hand.Contains(Card) &&
                    menu.SummonableCards.Contains(Card) && !_uses.Contains(CardId.Armadillo * 16) &&
                    Searchable(CardId.Nepyrim) && RecoverForArmadillo() &&
                    FinishAfterImperm(Card, CardId.Zirconia)) return true;
                if (Card.Id == CardId.Nepyrim && Card.Location == CardLocation.Hand && Bot.Hand.Contains(Card) &&
                    menu.SummonableCards.Contains(Card) && !_uses.Contains(CardId.Nepyrim * 16) &&
                    Searchable(CardId.Dispersion) && !DefaultCheckWhetherCardIdIsNegated(CardId.Dispersion) &&
                    CanPlayMirrorSpell() && ReadTable().Space > 0 && MasterAfterImperm(Card)) return true;
            }
            if ((Card.IsCode(RevivalAttackers) || Card.Id == CardId.Lazuli) &&
                !_normalUsed && Bot.Hand.Count == 2 && MirrorMainPhase())
            {
                var shadow = menu.ActivableCards.Where((c, i) => c.Id == CardId.Shadow &&
                    menu.ActivableDescs[i] == Util.GetStringId(CardId.Shadow, 0)).FirstOrDefault();
                if (shadow != null && menu.SummonableCards.Contains(Card) &&
                    MirrorRevival(shadow, Card, RevivalDiscard(Bot.Hand)) != null) return true;
            }
            if (!MirrorNormal(Card, _mirrorSpellNegated) ||
                !Grave(CardId.HarpiesFeatherDuster) && !_mirrorSpellNegated) return false;
            Decide();
            return _stop && Duel.Phase == DuelPhase.Main1 && menu != null && menu.CanBattlePhase &&
                Duel.CurrentChain.Count == 0 && !_lifetime.IsCancellationRequested &&
                !Hand(CardId.HarpiesFeatherDuster) && Card == MirrorAttacker(menu.SummonableCards, false, _mirrorSpellNegated);
        }

        private bool CanKeepSpell(ClientCard spell)
        {
            return spell != null && !spell.IsDisabled() && !DefaultCheckWhetherCardIsNegated(spell) && CanPlayMirrorSpell();
        }

        private bool CanPlayMirrorSpell()
        {
            if (Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled() &&
                    c.IsCode(_CardId.ImperialOrder, _CardId.AntiSpellFragrance)) ||
                Enemy.GetFaceupMonsters().Any(c => !c.IsDisabled() &&
                    c.IsCode(CardId.SpellCanceller, _CardId.DiabellzeOfTheOriginalSin))) return false;
            if (Enemy.GetSpells().Any(c => c.IsFaceup() && !c.IsDisabled() && c.Id == CardId.SecretVillage) &&
                Enemy.GetFaceupMonsters().Any(c => c.HasRace(CardRace.SpellCaster)) &&
                !Bot.GetFaceupMonsters().Any(c => c.HasRace(CardRace.SpellCaster))) return false;
            int blocked = 0;
            foreach (var source in _sealed)
                if (Enemy.MonsterZone.Contains(source.Key) && source.Key.IsFaceup()) blocked |= source.Value;
            return Enumerable.Range(0, 5).Any(i => Bot.SpellZone[i] == null &&
                (blocked & (256 << i)) == 0 && !infiniteImpermanenceNegatedColumns.Contains(i));
        }

        private IList<ClientCard> ShadowReturns(IList<ClientCard> cards, int min, int max)
        {
            int[] order = { CardId.Garnet, CardId.Lurrie, CardId.Crystal, CardId.Quartz, CardId.Lazuli, CardId.Fusion };
            var link = Duel.GetCurrentSolvingChainInfo();
            if (Duel.Player == 0 && Duel.Phase == DuelPhase.Standby && link != null && link.ActivatePlayer == 0 &&
                link.ActivateLocation == CardLocation.MonsterZone && Index(CardId.Shadow, link.ActivateDescription) == 1 &&
                !Duel.IsCurrentSolvingChainNegated() && min > 0 && min == max && min < cards.Count &&
                cards.All(c => c.Controller == 0 && c.Location == CardLocation.Hand && Bot.Hand.Contains(c)))
            {
                // Keep one live board clear without changing the order of the other returns.
                var duster = cards.FirstOrDefault(c => c.Id == CardId.HarpiesFeatherDuster);
                if (DefaultHarpiesFeatherDusterFirst() && CanKeepSpell(duster))
                {
                    var rest = cards.Where(c => c != duster).Distinct().ToList();
                    if (rest.Count > min)
                    {
                        var attacker = MirrorAttacker(rest, true, allowFairies: true);
                        if (attacker != null) rest.Remove(attacker);
                    }
                    if (rest.Count >= min) return Prefer(rest, min, max, order) ?? rest.Take(min).ToList();
                }
                if (duster == null && cards.Count >= min + 2)
                {
                    var spell = cards.FirstOrDefault(c => c.Id == CardId.Dispersion);
                    if (spell == null && cards.Count == min + 2 && cards.Count == Bot.Hand.Count &&
                        cards.Distinct().Count() == cards.Count)
                    {
                        var normal = RevivalAttacker(cards);
                        var discard = RevivalDiscard(cards);
                        if (MirrorRevival(link.RelatedCard, normal, discard) != null)
                            return cards.Where(c => c != normal && c != discard).ToList();
                    }
                    var material = CanKeepSpell(spell) ? MirrorMaterial(cards) : null;
                    if (material != null)
                    {
                        var rest = cards.Where(c => c != spell && c != material).Distinct().ToList();
                        if (rest.Count >= min) return Prefer(rest, min, max, order) ?? rest.Take(min).ToList();
                    }
                }
            }
            return Prefer(cards, min, max, order);
        }

        // Quartz resolves above Nepyrim. Return the other copy so the
        // reviving one stays in the graveyard. Sending that spare puts a
        // Fairy back in reach of Phantom without spending another hand card.
        private ClientCard RecoverOtherNepyrim(IList<ClientCard> cards, int min, int max)
        {
            var quartz = Duel.GetCurrentSolvingChainInfo();
            if (min != 1 || max != 1 || Duel.SolvingChainIndex != 2 || quartz == null ||
                quartz.ActivatePlayer != 0 || !quartz.IsActivateCode(CardId.Quartz) ||
                quartz.ActivateLocation != CardLocation.Grave || Duel.IsCurrentSolvingChainNegated() ||
                Duel.NegatedChainIndexList.Contains(1) || !_dispersionSearch || !_dispersionFusion ||
                !Field(CardId.Armadillo) || !Field(CardId.Phantom) || !Field(CardId.Seraphinite) || Field(CardId.Rose) ||
                Bot.Hand.Any(c => c.IsCode(CardId.Nepyrim, CardId.Hollow, CardId.Garnet, CardId.Lazuli, CardId.Fusion)) ||
                GraveRecoveryBlocked() || DefaultCheckWhetherCardIdIsNegated(CardId.Nepyrim) ||
                DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand) || ReadTable().Space == 0)
                return null;
            var first = Duel.CurrentChainInfo[0];
            if (first.ActivatePlayer != 0 || !first.IsActivateCode(CardId.Nepyrim) ||
                first.ActivateLocation != CardLocation.Grave || first.ActivateDescription != Util.GetStringId(CardId.Nepyrim, 2) ||
                !Bot.Graveyard.Contains(first.RelatedCard) || !cards.Contains(first.RelatedCard)) return null;
            var other = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                c.Id == CardId.Nepyrim && c != first.RelatedCard && Bot.Graveyard.Contains(c));
            if (other != null) _quartzRevival = first;
            return other;
        }

        protected override IList<ClientCard> SelectRoute(int source, IList<ClientCard> cards,
            int min, int max, int hint, bool cancelable)
        {
            if (source == CardId.Fusion && _impermFusion != null)
            {
                var current = Duel.GetCurrentSolvingChainInfo();
                if (current != null && current.ActivatePlayer == 0 && current.ActivateLocation == CardLocation.SpellZone &&
                    current.RelatedCard == _impermFusion && !Duel.IsCurrentSolvingChainNegated())
                {
                    if (hint == HintMsg.SpSummon && min == 1 && max == 1)
                    {
                        var target = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Extra &&
                            c.Id == CardId.Zirconia && Bot.ExtraDeck.Contains(c));
                        if (target == null || !Hand(CardId.Nepyrim) ||
                            !Bot.GetFaceupMonsters().Any(c => c.CurrentCode == CardId.Armadillo)) return null;
                        _zirconia = current;
                        return new[] { target };
                    }
                    if (hint == HintMsg.FusionMaterial && current == _zirconia)
                    {
                        var rock = cards.FirstOrDefault(c => c.CurrentCode == CardId.Armadillo && c.IsFaceup() &&
                            c.Location == CardLocation.MonsterZone && Bot.MonsterZone.Contains(c));
                        var fairy = cards.FirstOrDefault(c => c.Id == CardId.Nepyrim &&
                            c.Location == CardLocation.Hand && Bot.Hand.Contains(c));
                        return Prefer(new[] { rock, fairy }, min, max, CardId.Armadillo, CardId.Nepyrim);
                    }
                }
            }
            if (source == CardId.Dispersion)
            {
                if (hint == HintMsg.SpSummon) _mode = 1;
                if (hint == HintMsg.AddToHand) _mode = 2;
                if (_mirrorDispersion != null)
                {
                    var mirror = SelectMirrorFusion(cards, min, max, hint, cancelable);
                    if (mirror != null) return mirror;
                }
                if ((hint == HintMsg.SpSummon || hint == HintMsg.FusionMaterial) && PreservePhantomPair())
                {
                    int body = DispersionFinisher();
                    if (body != 0 && hint == HintMsg.SpSummon) return Prefer(cards, min, max, body);
                    if (body == CardId.Seraphinite)
                        return Prefer(cards, min, max, CardId.Master, CardId.EffectVeiler, CardId.Rose, CardId.Zirconia);
                    if (body == CardId.Zirconia) return Prefer(cards, min, max, CardId.Rose, CardId.Master, CardId.Phantom);
                }
            }
            if (source == CardId.Phantom || source == CardId.Nepyrim)
            {
                var battle = SelectBattleFusion(source, cards, min, max, hint);
                if (battle != null) return battle;
            }
            if (source == CardId.Fusion && Field(CardId.Shadow) && Grave(Sequence) && _uses.Contains(Sequence * 16) &&
                Bot.GetFaceupMonsters().Any(c => c.Id == CardId.Zirconia && _noDirect.Contains(c)))
            {
                if (hint == HintMsg.SpSummon) return Prefer(cards, min, max, CardId.Seraphinite);
                if (hint == HintMsg.FusionMaterial)
                {
                    var rock = cards.FirstOrDefault(c => c.Id == CardId.Zirconia && _noDirect.Contains(c) &&
                        c.Location == CardLocation.MonsterZone && Bot.MonsterZone.Contains(c));
                    var light = cards.FirstOrDefault(c => c.Id == CardId.EffectVeiler &&
                        c.Location == CardLocation.Hand && Bot.Hand.Contains(c));
                    return Prefer(new[] { rock, light }, min, max, CardId.Zirconia, CardId.EffectVeiler);
                }
            }
            var planned = Intended(source, cards, min, max, hint);
            if (planned != null) return planned;
            if (source == CardId.Dispersion && hint == HintMsg.SpSummon && min == 1 && max == 1)
            {
                var target = DispersionBattleTarget(cards);
                if (target != null) return new[] { target };
            }
            if (source == CardId.Tract && (hint == HintMsg.AddToHand || hint == HintMsg.Discard) &&
                min == 1 && max == 1 && !_normalUsed && !_gemOnly && !_requiemSummoned &&
                !_uses.Contains(Engraver * 16 + 2) && Bot.DeckTrackingActive && !Grave(Engraver) &&
                Bot.HasInExtra(Requiem) && Live(Crimson) && Bot.MonsterZone.Take(5).Any(c => c == null) &&
                !Enemy.HasInSpellZone(_CardId.DeckLockdown, true, true) &&
                !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand))
            {
                var tract = Duel.GetCurrentSolvingChainInfo();
                if (tract != null && tract.ActivatePlayer == 0 && tract.IsActivateCode(CardId.Tract) &&
                    tract.ActivateLocation == CardLocation.SpellZone && tract.ActivateDescription == Util.GetStringId(CardId.Tract, 0) &&
                    !Duel.IsCurrentSolvingChainNegated())
                {
                    // Without a committed search, keep the last Deck Engraver
                    // for Crimson. Discarding Lurrie preserves the Normal Summon.
                    if (hint == HintMsg.AddToHand && Hand(CardId.Lurrie) && Hand(Engraver) && Bot.HasInDeck(Crimson) &&
                        Bot.GetCardCountInDeck(Engraver) == 1 && !_uses.Contains(Crimson * 16) &&
                        !DefaultCheckWhetherCardIdIsNegated(Crimson) &&
                        !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck))
                    {
                        var add = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Deck &&
                            c.Id == Crimson);
                        if (add != null) return new[] { add };
                    }
                    // Tract shuffles the hand before the discard. Whether Lurrie
                    // was drawn or searched, keep it for the Normal Summon when
                    // both Engravers are in hand and Crimson has none left to send.
                    if (hint == HintMsg.Discard && !Bot.HasInDeck(Engraver))
                    {
                        var offered = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Hand &&
                            Bot.Hand.Contains(c)).Distinct().ToList();
                        if (offered.Any(c => c.Id == CardId.Lurrie) && offered.Count(c => c.Id == Engraver) == 2)
                            return new[] { offered.First(c => c.Id == Engraver) };
                    }
                }
            }

            if (source == CardId.Masquerena && hint == HintMsg.SpSummon)
                return Prefer(cards, min, max, CardId.LittleKnight);
            if (source == CardId.Brilliant && cards.All(c => c.Location == CardLocation.Hand) && hint != HintMsg.FusionMaterial)
                return Prefer(cards, min, max, CardId.Fusion);
            if (source == CardId.Shadow)
            {
                if (hint == HintMsg.Destroy) return Threat(cards, min, max);
                if (hint == HintMsg.SpSummon && min == 1 && max == 1 && MirrorShadowLink(Duel.GetCurrentSolvingChainInfo()) &&
                    !Duel.IsCurrentSolvingChainNegated() && Bot.Graveyard.Contains(_mirrorTarget) && cards.Contains(_mirrorTarget))
                {
                    AI.SelectPosition(CardPosition.FaceUpAttack);
                    return new[] { _mirrorTarget };
                }
                if (hint == HintMsg.SpSummon)
                    return Field(CardId.Masquerena) ? Prefer(cards, min, max, Sequence, CardId.Crystal, CardId.Hollow, CardId.Nepyrim)
                        : Prefer(cards, min, max, CardId.Crystal, CardId.Nepyrim, CardId.Hollow, Crimson, Engraver);
                if (hint == HintMsg.ToDeck) return ShadowReturns(cards, min, max);
                if (cards.All(c => c.Location == CardLocation.Hand)) return Prefer(cards, min, max, CardId.Fusion, CardId.Garnet, CardId.Lazuli);
            }
            if (source == CardId.LittleKnight && hint == HintMsg.Remove)
                return Threat(cards, min, max) ?? Prefer(cards, min, max, CardId.LittleKnight);
            if (source == CardId.Tract) return Prefer(cards, min, max, CardId.Lurrie, Engraver, Crimson);
            if (source == Engraver && hint == HintMsg.AddToHand) return Prefer(cards, min, max, CardId.Tract);
            if (source == CardId.Sprind && hint == HintMsg.ToGrave) return Prefer(cards, min, max, CardId.Crystal);
            if (source == CardId.Crystal && hint == HintMsg.Remove) return Prefer(cards, min, max, Lacrima);
            if (source == CardId.Crystal && hint == HintMsg.ToGrave)
                return Field(CardId.Phantom) || Grave(CardId.Phantom) || Field(CardId.Rose) ? Prefer(cards, min, max, CardId.Hollow, CardId.Nepyrim)
                    : Prefer(cards, min, max, CardId.Nepyrim, CardId.Hollow);
            if (source == Sequence && hint == HintMsg.FusionMaterial && Grave(CardId.Tract))
                return Prefer(cards, min, max, Engraver, Requiem, CardId.Lurrie, Crimson);
            if (source == CardId.Quartz && hint == HintMsg.AddToHand)
            {
                var other = RecoverOtherNepyrim(cards, min, max);
                if (other != null) return new[] { other };
                return !Field(CardId.Rose) && !_dispersionSearch ? Prefer(cards, min, max, CardId.Hollow, CardId.Nepyrim, CardId.Lazuli)
                    : Prefer(cards, min, max, CardId.Nepyrim, CardId.Hollow, CardId.Lazuli);
            }
            if (source == CardId.Armadillo)
                return Prefer(cards, min, max, SearchKnight(ReadTable()), CardId.Hollow, CardId.Nepyrim, CardId.Quartz, CardId.Garnet);
            if (source == CardId.Nepyrim && hint == HintMsg.ToGrave)
            {
                var link = Duel.GetCurrentSolvingChainInfo();
                bool revival = min == 1 && max == 1 && link != null && link.ActivatePlayer == 0 &&
                    link.IsActivateCode(CardId.Nepyrim) && link.ActivateLocation == CardLocation.Grave &&
                    link.ActivateDescription == Util.GetStringId(CardId.Nepyrim, 2) && !Duel.IsCurrentSolvingChainNegated();
                if (revival && link == _quartzRevival && Bot.Graveyard.Contains(link.RelatedCard))
                {
                    var copy = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Hand &&
                        c.Id == CardId.Nepyrim && Bot.Hand.Contains(c));
                    if (copy != null) return new[] { copy };
                }
                if (revival && _normalUsed && !_serSpent && !_mirrorRedrawNegated && Field(CardId.Seraphinite) && Grave(Engraver) &&
                    _uses.Contains(CardId.Shadow * 16) && _uses.Contains(CardId.Shadow * 16 + 1))
                {
                    // After regular Fusion, Crimson was already used as material.
                    // Otherwise send the returned Nepyrim and keep Crimson for Seraphinite.
                    if (_crimsonDispersionNegated && Grave(Crimson) || _dispersionFusion && Hand(Crimson))
                    {
                        int id = _crimsonDispersionNegated ? CardId.InfiniteImpermanence : CardId.Nepyrim;
                        var send = cards.FirstOrDefault(c => c.Id == id && c.Location == CardLocation.Hand && Bot.Hand.Contains(c));
                        if (send != null) return new[] { send };
                    }
                }
                var sendOrder = Prefer(cards, min, max, CardId.Hollow, CardId.Garnet, CardId.Lazuli, CardId.Fusion,
                    _CardId.HarpiesFeatherDuster, _CardId.EffectVeiler, _CardId.AshBlossom);
                if (revival && Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 &&
                    Grave(CardId.Tract) && _uses.Contains(Engraver * 16 + 2) && Field(Crimson) &&
                    Field(CardId.Sprind) && Field(CardId.Crystal) &&
                    !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand))
                {
                    var offered = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Hand &&
                        Bot.Hand.Contains(c)).ToList();
                    // With no preferred send, keep Called for the next interruption.
                    // Crimson is already on board and Tract was Engraver's only search.
                    if (sendOrder == null && offered.Any(c => c.Id == CardId.CalledByTheGrave))
                        return Prefer(offered, min, max, Crimson, Engraver);
                    if (sendOrder != null && sendOrder[0].Id == CardId.AshBlossomJoyousSpring &&
                        Bot.Hand.Contains(sendOrder[0]) && !DefaultCheckWhetherCardIsNegated(sendOrder[0]))
                    {
                        var spare = offered.FirstOrDefault(c => c.Id == Engraver);
                        if (spare != null) return new[] { spare };
                    }
                }
                return sendOrder;
            }
            if (source == CardId.Nepyrim && hint == HintMsg.Summon)
                return Prefer(cards, min, max, CardId.Armadillo, CardId.Nepyrim, CardId.Quartz, CardId.Garnet, CardId.Lazuli);
            if (source == CardId.Nepyrim && hint == HintMsg.AddToHand && _failedSearch &&
                !Grave(CardId.Fusion) && !Field(CardId.Phantom) && !Hand(CardId.Hollow) &&
                !_uses.Contains(CardId.Hollow * 16) && Bot.HasInDeck(CardId.Fusion))
                return Prefer(cards, min, max, CardId.Hollow, CardId.Dispersion);
            if (source == CardId.Nepyrim && hint == HintMsg.AddToHand && _dispersionSearch && Field(CardId.Phantom))
                return Prefer(cards, min, max, CardId.Quartz, CardId.Hollow, CardId.Fusion);
            if ((source == CardId.Nepyrim || source == CardId.Phantom) && hint == HintMsg.AddToHand)
                return Prefer(cards, min, max, Hand(CardId.Dispersion) ? CardId.Hollow : CardId.Dispersion, CardId.Fusion, CardId.Nepyrim);
            if (source == CardId.Dispersion && hint == HintMsg.AddToHand)
            {
                _dispersionSearch = true;
                return Prefer(cards, min, max, Field(CardId.Armadillo) && !Hand(CardId.Hollow) ? CardId.Hollow : CardId.Armadillo, CardId.Nepyrim);
            }
            if (source == CardId.Dispersion || source == CardId.Fusion || source == CardId.Brilliant || source == CardId.Phantom)
            {
                if (hint == HintMsg.SpSummon)
                    return Prefer(cards, min, max, !Field(CardId.Sprind) && ((source == CardId.Dispersion || source == CardId.Brilliant) && !Field(CardId.Seraphinite)
                        || source == CardId.Phantom && Field(CardId.Rose))
                        ? CardId.Seraphinite : CardId.Rose, CardId.Master, CardId.Zirconia, CardId.Seraphinite);
                if (hint == HintMsg.FusionMaterial)
                {
                    ChainInfo link = RouteLink();
                    if (_fusion != link)
                    {
                        _fusion = link;
                        _firstMaterial = 0;
                    }
                    var pick = _firstMaterial == CardId.Nepyrim
                        ? Prefer(cards, min, max, source == CardId.Brilliant || (source == CardId.Dispersion && _dispersionSearch &&
                            !Field(CardId.Armadillo) && !Hand(CardId.Garnet)) ? CardId.Hollow : CardId.Quartz,
                            CardId.Quartz, CardId.Hollow, CardId.Lazuli, CardId.Garnet, CardId.Nepyrim)
                        : Prefer(cards, min, max, CardId.Nepyrim, CardId.Quartz, CardId.Lazuli, CardId.Garnet, CardId.Hollow, CardId.Armadillo);
                    if (pick != null && pick.Count > 0) _firstMaterial = pick[0].Id;
                    return pick;
                }
            }
            if (source == CardId.Rose && hint == HintMsg.Destroy) return Threat(cards, min, max);
            return base.SelectRoute(source, cards, min, max, hint, cancelable);
        }
    }
}
