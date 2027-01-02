using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using WindBot.Game.AI.Enums;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game.AI.Decks
{
    // Replan every idle menu and bind accepted searches to the resolving link.
    [Deck("Kairyu-Shin", "AI_Kairyu-Shin")]
    public class KairyuShinExecutor : RouteExecutor
    {
        public static class CardId
        {
            // Monsters
            public const int Penguin = 12975671; // First Penguin
            public const int Jellyfish = 95824983; // Electric Jellyfish
            public const int Kairyu = 23931679; // Ocean Dragon Lord - Kairyu-Shin
            public const int Atlantis = 43797906; // Warrior of Atlantis
            public const int Kraken = 69436288; // Doom Kraken
            public const int Whale = 96546575; // Mega Fortress Whale
            public const int Gagagigo = 43793530; // Giga Gagagigo
            public const int Raiho = 81275309; // General Raiho of the Ice Barrier
            public const int AshBlossomJoyousSpring = 14558127; // Ash Blossom & Joyous Spring

            // Spell Cards
            public const int Ocean = 295517; // A Legendary Ocean
            public const int SeaStealthII = 58203736; // Sea Stealth II
            public const int Sonar = 22819092; // Fish Sonar
            public const int Tachyon = 7477101; // Seventh Tachyon
            public const int CalledByTheGrave = 24224830; // Called by the Grave
            public const int HarpiesFeatherDuster = 18144506; // Harpie's Feather Duster
            public const int Terraforming = 73628505; // Terraforming

            // Trap Cards
            public const int StealthAttack = 19089195; // Sea Stealth Attack
            public const int Reef = 95602345; // Kairyu-Shin's Dark Reef
            public const int InfiniteImpermanence = 10045474; // Infinite Impermanence

            // Extra Deck
            public const int Brionac = 50321796; // Brionac, Dragon of the Ice Barrier
            public const int Ark = 48739166; // Number 101: Silent Honor ARK
            public const int DarkArk = 12744567; // Number C101: Silent Honor DARK
            public const int StealthKragen = 67557908; // Number 4: Stealth Kragen
            public const int KragenSpawn = 94942656; // Stealth Kragen Spawn
            public const int NightmareShark = 31320433; // Number 47: Nightmare Shark
            public const int Grampulse = 85252081; // Super Quantal Mech Beast Grampulse
            public const int Lancer = 1269512; // Full Armored Utopic Ray Lancer
            public const int Fortress = 20145685; // Xyz Armor Fortress
            public const int Gungnir = 65749035; // Gungnir, Dragon of the Ice Barrier
            public const int WhiteAuraWhale = 5614808; // White Aura Whale
            public const int CoralAnemone = 79130389; // Marincess Coral Anemone
            public const int Codaedalus = 95627840; // Codaedalus
            public const int SpiderShark = 37279508; // Number 37: Hope Woven Dragon Spider Shark

            // Other card references
            public const int Umi = 22702055; // Umi
            public const int Chengying = 96633955; // Swordsoul Supreme Sovereign - Chengying
            public const int Necrovalley = 47355498; // Necrovalley
            public const int Chaotic = 7894706; // The Chaotic Phantasmal Sacred Beasts
            public const int RaigekiBreak = 4178474; // Raigeki Break
            public const int CyberTwinDragon = 74157028; // Cyber Twin Dragon
            public const int Mataza = 22609617; // Mataza the Zapper
            public const int Hayabusa = 21015833; // Hayabusa Knight
            public const int CyberEndDragon = 1546123; // Cyber End Dragon
            public const int SpearDragon = 31553716; // Spear Dragon
            public const int AncientGearGolem = 83104731; // Ancient Gear Golem
            public const int TwinSwordMarauder = 40225398; // Twin-Sword Marauder
            public const int OjamaToken = 29843092; // Ojama Token
            public const int Waboku = 12607053; // Waboku
            public const int ThreateningRoar = 36361633; // Threatening Roar
            public const int OneDayOfPeace = 33782437; // One Day of Peace
            public const int HallowedLifeBarrier = 88789641; // Hallowed Life Barrier
            public const int NightmaresSteelcage = 58775978; // Nightmare's Steelcage
            public const int TheDarkDoor = 30606547; // The Dark Door
            public const int SpiritBarrier = 53239672; // Spirit Barrier
            public const int VengefulBogSpirit = 95220856; // Vengeful Bog Spirit
            public const int Stumbling = 34646691; // Stumbling
            public const int GaiaPower = 56594520; // Gaia Power
            public const int Umiiruka = 82999629; // Umiiruka
            public const int MoltenDestruction = 19384334; // Molten Destruction
            public const int RisingAirCurrent = 45778932; // Rising Air Current
            public const int LuminousSpark = 81777047; // Luminous Spark
            public const int MysticPlasmaZone = 18161786; // Mystic Plasma Zone
        }

        private ClientCard _temporaryMonster;

        public KairyuShinExecutor(GameAI ai, Duel duel) : base(ai, duel)
        {
            if (AI.Game != null && AI.Game.Connection != null)
                AI.Game.Connection.Disconnected += OnDisconnected;
            // Terraforming in RouteExecutor accepts the first offer unconditionally
            // under an open search window. Compare it with the other starters here.
            var terraforming = Executors.FirstOrDefault(e => e.Type == ExecutorType.Activate && e.CardId == CardId.Terraforming);
            if (terraforming != null)
                Executors.Remove(terraforming);

            AddExecutor(ExecutorType.Activate, CardId.InfiniteImpermanence, BreakBoard);
            AddExecutor(ExecutorType.Activate, CardId.Jellyfish, () => TryPlan(UseJellyfish));
            AddExecutor(ExecutorType.Activate, CardId.Whale, UseWhale);
            AddExecutor(ExecutorType.Activate, CardId.StealthAttack, UseStealthAttack);
            AddExecutor(ExecutorType.Activate, CardId.Reef, UseReef);
            AddExecutor(ExecutorType.Activate, CardId.Kraken, UseKraken);

            AddExecutor(ExecutorType.Activate, CardId.Terraforming, () => TryPlan(() => Ready() && Searchable(CardId.Ocean)));
            AddExecutor(ExecutorType.Activate, CardId.Atlantis, () => TryPlan(() => !Field(CardId.Ocean)
                && !Hand(CardId.Ocean) && Searchable(CardId.Ocean) && Ready()));
            AddExecutor(ExecutorType.Activate, CardId.Ocean, () => TryPlan(() => !Field(CardId.Ocean) && Ready()));
            AddExecutor(ExecutorType.Activate, CardId.SeaStealthII, () => Card.Location == CardLocation.SpellZone
                && Card.IsFaceup() ? UseSeaStealthII() : TryPlan(UseSeaStealthII));
            AddExecutor(ExecutorType.SpSummon, CardId.Penguin, () => TryPlan(() =>
                !Active(CardId.Kairyu) && (Hand(CardId.Kairyu) || Searchable(CardId.Kairyu))));
            AddExecutor(ExecutorType.Activate, CardId.Sonar, () => TryPlan(() => Ready() && DefaultCheckWhetherBotCanSearch()));
            AddExecutor(ExecutorType.Activate, CardId.Penguin, () => !PenguinDirectFinish() && TryPlan(SearchWithPenguin));
            AddExecutor(ExecutorType.Activate, CardId.Kairyu, UseDragon);
            AddExecutor(ExecutorType.Activate, CardId.Tachyon, () => TryPlan(SearchWithTachyon));

            AddExecutor(ExecutorType.Summon, CardId.Jellyfish, () => TryPlan(() => !Active(CardId.Jellyfish) || HasUmi()));
            AddExecutor(ExecutorType.Summon, CardId.Kairyu, () => TryPlan(() => !Active(CardId.Kairyu) || TributeFree()));
            AddExecutor(ExecutorType.Summon, CardId.Whale, () => TryPlan(() => HasUmi() && SpareTributes()));
            // Defer Raiho to Main Phase 2 when the current attackers can finish.
            AddExecutor(ExecutorType.Summon, CardId.Raiho, () => !KeepRankFourAttackers(beforeTribute: true) && TryPlan(SpareTributes));
            AddExecutor(ExecutorType.Summon, CardId.Gagagigo, () => TryPlan(() => TributeFree() || SpareTributes()));
            AddExecutor(ExecutorType.Summon, CardId.Atlantis, () => TryPlan(() => Field(CardId.Ocean) || !Searchable(CardId.Ocean)));
            AddExecutor(ExecutorType.Summon, CardId.Kraken, () => !HoldKrakenForGiga()
                && TryPlan(() => !HasUmi() || Bot.GetMonsterCount() == 0));
            AddExecutor(ExecutorType.Repos, CardId.NightmareShark, RepositionSharkBeforePenguin);
            // Try a winning grant before committing the Normal Summon. If
            // the lone Shark leaves, Penguin may Special Summon itself instead.
            AddExecutor(ExecutorType.Activate, CardId.NightmareShark, () => Duel.MainPhase != null && Duel.CurrentChain.Count == 0
                && Bot.GetMonsterCount() == 1 && ActivateDescription == Util.GetStringId(CardId.NightmareShark, 1)
                && Duel.MainPhase.SummonableCards.Any(c => c.Controller == 0 && c.IsCode(CardId.Penguin))
                && UseNightmareShark());
            // First Penguin can search after a Normal Summon. Only its own Special Summon makes it a Tuner.
            AddExecutor(ExecutorType.Summon, CardId.Penguin, () => PenguinDirectFinish() || PenguinForCodaedalus()
                || TryPlan(() => Bot.GetMonsterCount() == 0));

            AddExecutor(ExecutorType.Repos, CardId.Gagagigo, StealthFinishPosition);
            AddExecutor(ExecutorType.Repos, CardId.Kairyu, StealthFinishPosition);
            AddExecutor(ExecutorType.Activate, CardId.HarpiesFeatherDuster, DusterFinish);
            AddExecutor(ExecutorType.SpSummon, CardId.NightmareShark, SummonNightmareShark);
            AddExecutor(ExecutorType.Activate, CardId.NightmareShark, UseNightmareShark);
            AddExecutor(ExecutorType.SpSummon, CardId.Grampulse, SummonGrampulse);
            AddExecutor(ExecutorType.Activate, CardId.Grampulse, UseGrampulse);
            AddExecutor(ExecutorType.SpSummon, CardId.Lancer, SummonLancer);
            AddExecutor(ExecutorType.SpSummon, CardId.Fortress, SummonFortress);
            AddExecutor(ExecutorType.Activate, CardId.Lancer, UseLancer);
            AddExecutor(ExecutorType.SpSummon, CardId.StealthKragen, KragenBeforeArk);
            // The 101s and Brionac are primarily reveals. Spend spare bodies only for removal.
            AddExecutor(ExecutorType.SpSummon, CardId.Ark, SummonNumber);
            AddExecutor(ExecutorType.Activate, CardId.Ark, () => Ready() && (AI.SelectingEffectYn || Enemy.GetMonsterCount() > 0));
            AddExecutor(ExecutorType.SpSummon, CardId.DarkArk, SummonNumber);
            AddExecutor(ExecutorType.Activate, CardId.DarkArk, () => Ready() &&
                (Card.Location == CardLocation.Grave ? Grave(CardId.Ark) : Enemy.GetMonsterCount() > 0));
            AddExecutor(ExecutorType.SpSummon, CardId.StealthKragen, SummonKragen);
            AddExecutor(ExecutorType.Activate, CardId.StealthKragen, UseKragen);
            AddExecutor(ExecutorType.Activate, CardId.KragenSpawn, UseKragen);
            AddExecutor(ExecutorType.SpSummon, CardId.Codaedalus, SummonCodaedalus);
            AddExecutor(ExecutorType.Activate, CardId.Codaedalus, UseCodaedalus);
            AddExecutor(ExecutorType.SpSummon, CardId.WhiteAuraWhale, SummonWhiteAuraWhale);
            AddExecutor(ExecutorType.Activate, CardId.WhiteAuraWhale, UseWhiteAuraWhale);
            AddExecutor(ExecutorType.SpSummon, CardId.Brionac, SummonBrionac);
            AddExecutor(ExecutorType.Activate, CardId.Brionac, UseBrionac);
            AddExecutor(ExecutorType.SpSummon, CardId.Gungnir, SummonGungnir);
            AddExecutor(ExecutorType.Activate, CardId.Gungnir, UseGungnir);
            AddExecutor(ExecutorType.SpSummon, CardId.CoralAnemone, SummonCoralAnemone);
            AddExecutor(ExecutorType.Activate, CardId.CoralAnemone, UseCoralAnemone);
            AddExecutor(ExecutorType.SpSummon, CardId.SpiderShark, SummonSpiderShark);
            AddExecutor(ExecutorType.Activate, CardId.SpiderShark, UseSpiderShark);
            AddExecutor(ExecutorType.Repos, Reposition);
            AddExecutor(ExecutorType.SpellSet, CardId.StealthAttack, () => !Bot.HasInSpellZone(CardId.StealthAttack) && DefaultSpellSet());
            // Reef can pay with Sea Stealth II and immediately free a backrow slot.
            AddExecutor(ExecutorType.SpellSet, CardId.Reef, () => DefaultSpellSet() ||
                (Bot.GetSpellCountWithoutField() == 4 && Field(CardId.SeaStealthII) && Field(CardId.StealthAttack)));
            AddExecutor(ExecutorType.SpellSet, () => !Card.IsCode(CardId.StealthAttack, CardId.Reef) && DefaultSpellSet());
            // After exhausting the live starters, keep a blocker against
            // visible lethal on an otherwise empty field.
            AddExecutor(ExecutorType.MonsterSet, CardId.AshBlossomJoyousSpring, () => Bot.GetMonsterCount() == 0
                && Bot.LifePoints > 0 && Enemy.GetFaceupMonsters().Where(c => c.IsAttack())
                    .Sum(c => Math.Max(0, c.Attack)) >= Bot.LifePoints);
        }

        // The modeled pool comes from the registered Standard list. Counts in a position
        // always come from tracking. A depleted search target is never put back by a plan.
        private static readonly int[] Waters =
        {
            CardId.Kairyu, CardId.Jellyfish, CardId.Kraken, CardId.Whale, CardId.Gagagigo,
            CardId.Raiho, CardId.Atlantis, CardId.Penguin
        };

        private static readonly int[] SonarTargets =
        {
            CardId.Kairyu, CardId.Jellyfish, CardId.Kraken, CardId.Whale, CardId.Gagagigo
        };

        private static readonly int[] Support =
        {
            CardId.StealthAttack, CardId.Ocean, CardId.Reef, CardId.SeaStealthII
        };

        private static readonly int[] Spells =
        {
            CardId.Ocean, CardId.SeaStealthII, CardId.Sonar, CardId.Tachyon, CardId.Terraforming
        };

        private static readonly Dictionary<int, int> MainCounts = new Dictionary<int, int>
        {
            { CardId.Penguin, 3 }, { CardId.Jellyfish, 3 }, { CardId.Kairyu, 3 }, { CardId.Atlantis, 3 },
            { CardId.Kraken, 1 }, { CardId.Whale, 1 }, { CardId.Gagagigo, 1 }, { CardId.Raiho, 1 },
            { CardId.AshBlossomJoyousSpring, 3 }, { CardId.Ocean, 3 }, { CardId.SeaStealthII, 2 },
            { CardId.Sonar, 3 }, { CardId.Tachyon, 3 }, { CardId.CalledByTheGrave, 2 },
            { CardId.HarpiesFeatherDuster, 1 }, { CardId.Terraforming, 1 },
            { CardId.StealthAttack, 2 }, { CardId.Reef, 1 }, { CardId.InfiniteImpermanence, 3 }
        };

        [Flags]
        private enum Use
        {
            None = 0, Normal = 1, Sonar = 2, Tachyon = 4, Penguin = 8, Jellyfish = 16,
            Kairyu = 32, WaterExtra = 64, XyzExtra = 128, Negate = 256, Kraken = 512, Whale = 1024
        }

        // A root offer has no references into the protocol state. The effect and
        // candidate location are rechecked when the dispatcher reaches this choice.
        private sealed class Move
        {
            public readonly ExecutorType Kind;
            public readonly int Source;
            public readonly CardLocation From;
            public int Target, Payment, Reveal, SecondTribute;
            public CardLocation PayFrom;
            public bool SummonNormal, SetPenguin;

            public Move(ExecutorType kind, int source, CardLocation from)
            {
                Kind = kind;
                Source = source;
                From = from;
            }

            public Move(int source, CardLocation from, int target = 0)
                : this(ExecutorType.Activate, source, from)
            {
                Target = target;
            }

            public bool Matches(ExecutorType kind, int source, CardLocation from)
            {
                return Kind == kind && Source == source && From == from;
            }
        }

        private struct Body
        {
            public int Id, Code, Level, Type, Power;
            public bool Live, Water, FaceUp, Main, CanAttack;
        }

        // Shared by descendants, never mutated once capture is complete.
        private sealed class Conditions
        {
            public readonly List<Move> Offers = new List<Move>();
            public readonly Dictionary<int, NamedCard> Printed = new Dictionary<int, NamedCard>();
            public readonly Dictionary<int, int> Levels = new Dictionary<int, int>();
            public readonly HashSet<int> NonWater = new HashSet<int>();
            public readonly HashSet<int> Negated = new HashSet<int>();
            public bool Search, Brionac, WhiteAura, Ark, DarkArk, BanishSpell, BanishMonster, Drain, Necrovalley;
            public bool First, Battle, GravityBind, NewAttackBlocked, Maxx, Fuwalos, Purulia, OpposingUmi, OwnAttack, OwnReef;
            public bool Winda, NoSpecial, WaterOnly, NoDeckSummon, MonsterNegate, SpellNegate, ReefFinish;
            public int EnemyLife, Life, EnemyPower, EnemyCount, NonWaterCount, EnemySets;
            public int InitialOceans, DisabledColumns;
            public bool TachyonWhale;
        }

        private sealed class Position
        {
            public Conditions Rules;
            public List<int> Hand, Deck, Grave, Set;
            public List<Body> Bodies;
            public Use Used;
            public int Spaces, Backrow, Summons, Specials, Exposure;
            public bool Ocean, Sea, OtherUmi;

            public bool Umi { get { return Ocean || Sea || OtherUmi || Rules.OpposingUmi; } }
            public bool CanSpecial { get { return !Rules.NoSpecial && (!Rules.Winda || Specials == 0) && Spaces > 0; } }
            public bool CanSummonKraken
            {
                get
                {
                    return CanSpecial && Available(Use.Kraken) && Ready(CardId.Kraken)
                        && (!Rules.WaterOnly || !Rules.NonWater.Contains(CardId.Kraken));
                }
            }

            public bool Available(Use use) { return (Used & use) == 0; }
            public bool Live(int id) { return Bodies.Any(m => m.Live && m.Id == id); }
            public bool Have(int id) { return Hand.Contains(id) || Set.Contains(id); }
            public bool Ready(int id) { return !Rules.Negated.Contains(id); }

            public Position Copy()
            {
                var copy = (Position)MemberwiseClone();
                copy.Hand = new List<int>(Hand);
                copy.Deck = new List<int>(Deck);
                copy.Grave = new List<int>(Grave);
                copy.Set = new List<int>(Set);
                copy.Bodies = new List<Body>(Bodies);
                return copy;
            }

            public int Level(int id)
            {
                int level;
                if (Rules.Levels.TryGetValue(id, out level))
                    return Math.Max(1, level + Rules.InitialOceans - (Ocean ? 1 : 0));
                return Math.Max(1, Rules.Printed[id].Level - (Ocean ? 1 : 0));
            }

            public bool CanUseSpell(int id)
            {
                return Ready(id) && (Set.Contains(id) || (Hand.Contains(id) &&
                    (id == CardId.Ocean || Backrow > Rules.DisabledColumns)));
            }
        }

        private sealed class Decision
        {
            public Move First;
            public Position Predicted;
            public int Score;
            public bool CostObserved;
        }

        // The menu is a fresh object for each MSG_SELECT_IDLECMD. This cache lasts
        // only for the dispatcher's traversal of candidates within that one packet.
        private MainPhase _menu;
        private Decision _decision;
        private Decision _pending;
        private Position _expected;
        private int _link, _summons, _specials, _reefTurns;
        private Use _used;
        private bool _validated, _compatible;
        private bool _directAttack, _stealthUsed, _oceanInterrupted;
        private ClientCard _sharkAttacker;
        private ClientCard _removalFinisher;
        private IList<ClientCard> _removalTargets;
        private IList<ClientCard> _gungnirCosts;
        private bool _sharkTargetLost, _sharkAttackRestricted, _battlePrevented;
        private int _peaceDraws, _noDamageThrough;
        private readonly HashSet<int> _spentNegates = new HashSet<int>();
        private readonly HashSet<ClientCard> _summonedThisTurn = new HashSet<ClientCard>();
        private readonly Dictionary<ClientCard, int> _declaredAttacks = new Dictionary<ClientCard, int>();
        private ClientCard _observedAttacker;
        private bool _defenderLeftAfterBattle;
        private static readonly SemaphoreSlim SearchSlots = new SemaphoreSlim(2, 2);
        private readonly object _requestLock = new object();
        private CancellationTokenSource _request;
        private bool _disconnected;

        private bool ValidateDeck()
        {
            if (!Bot.DeckTrackingActive)
                return false;
            if (_validated)
                return _compatible;
            _validated = true;
            var known = Bot.Hand.Concat(Bot.GetMonsters()).Concat(Bot.GetSpells())
                .Concat(Bot.Graveyard).Concat(Bot.Banished).Where(c => c != null && c.Owner != 1).ToList();
            _compatible = MainCounts.Keys.All(id => NamedCard.Get(id) != null)
                && NamedCard.Get(CardId.Ocean).Alias == CardId.Umi
                && NamedCard.Get(CardId.Kairyu).Level == 5
                && Waters.All(id => NamedCard.Get(id).Attribute == (int)CardAttribute.Water)
                && NamedCard.Get(CardId.Gagagigo).HasType(CardType.Normal)
                && ValidReveal(CardId.Brionac, CardType.Synchro, 6)
                && NamedCard.Get(CardId.Brionac).Race == NamedCard.Get(CardId.Kairyu).Race
                && ValidReveal(CardId.Ark, CardType.Xyz, 4)
                && ValidReveal(CardId.DarkArk, CardType.Xyz, 5);
            if (!_compatible)
                Logger.WriteErrorLine("[Kairyu-Shin] Model card definitions differ from the loaded database.");
            if (!MainCounts.All(entry => Bot.GetCardCountInDeck(entry.Key)
                + known.Count(c => c.Id == entry.Key) == entry.Value)
                || Bot.ExtraDeck.Count != 12 + (Bot.HasInExtra(CardId.Fortress) ? 1 : 0)
                    + (Bot.HasInExtra(CardId.Gungnir) ? 1 : 0) + (Bot.HasInExtra(CardId.Codaedalus) ? 1 : 0)
                || !Bot.HasInExtra(CardId.CoralAnemone) || !Bot.HasInExtra(CardId.SpiderShark)
                || !Bot.HasInExtra(CardId.Brionac) || !Bot.HasInExtra(CardId.WhiteAuraWhale)
                || !Bot.HasInExtra(CardId.NightmareShark) || !Bot.HasInExtra(CardId.Grampulse)
                || !Bot.HasInExtra(CardId.Ark) || !Bot.HasInExtra(CardId.DarkArk) || !Bot.HasInExtra(CardId.Lancer)
                || !Bot.HasInExtra(CardId.StealthKragen) || Bot.ExtraDeck.Count(c => c.IsCode(CardId.KragenSpawn)) != 2)
                Logger.DebugWriteLine("[Kairyu-Shin] Tracked list differs from AI_Kairyu-Shin. Only observed resources will be used.");
            return _compatible;
        }

        private static bool ValidReveal(int id, CardType type, int level)
        {
            NamedCard card = NamedCard.Get(id);
            return card != null && card.HasType(type) && card.Level == level && card.Attribute == (int)CardAttribute.Water;
        }

        private bool MainEffect(ClientCard card, int desc)
        {
            if (card == null || card.Controller != 0 || !OnPreActivate(card) || DefaultCheckWhetherCardIsNegated(card))
                return false;
            if (card.Location == CardLocation.MonsterZone && card.IsFaceup())
            {
                if (card.IsCode(CardId.Jellyfish))
                    return desc == Util.GetStringId(CardId.Jellyfish, 0) || (desc == -1 && Duel.CurrentChain.Count == 0);
                if (card.IsCode(CardId.Penguin))
                    return desc == Util.GetStringId(CardId.Penguin, 1) || desc == -1;
                return card.IsCode(CardId.Kairyu) && (desc == 0 || desc == -1);
            }
            if (card.Location == CardLocation.Hand && card.IsCode(CardId.Atlantis))
                return desc == Util.GetStringId(CardId.Atlantis, 0) || desc == -1;
            return (card.Location == CardLocation.Hand || (card.Location == CardLocation.SpellZone && card.IsFacedown()))
                && Spells.Contains(card.Id) && (desc == 0 || desc == -1)
                && (card.IsCode(CardId.Ocean) || !DefaultCheckWhetherSpellActivateWillBeNegated(card));
        }

        private Position Capture(MainPhase menu)
        {
            var enemies = Enemy.GetFaceupMonsters();
            var own = Bot.GetMonsters();
            var live = own.Concat(enemies).Where(c => c.IsFaceup() && !c.IsDisabled()).ToList();
            bool bog = Enemy.HasInSpellZone(CardId.VengefulBogSpirit, true, true);
            var rules = new Conditions
            {
                MonsterNegate = enemies.Any(c => !c.IsDisabled() && !_spentNegates.Contains(c.Id) && Disruption(c) >= 3),
                SpellNegate = enemies.Any(c => !c.IsDisabled() && !_spentNegates.Contains(c.Id)
                    && (Disruption(c) == 2 || Disruption(c) == 4)),
                First = Duel.Turn == 1,
                // Mega can attack directly through a monster, but Spirit Barrier
                // prevents that damage until the last monster leaves.
                Battle = BattleDamageAvailable(menu) && !SpiritStopsDirect(),
                GravityBind = Enemy.HasInSpellZone((int)Floodgate.GravityBind, true, true),
                NewAttackBlocked = bog || Enemy.HasInSpellZone(CardId.Stumbling, true, true),
                Life = Bot.LifePoints, EnemyLife = Enemy.LifePoints,
                EnemyCount = Enemy.GetMonsterCount(),
                EnemyPower = enemies.Where(c => c.IsAttack()).Sum(c => Math.Max(0, c.Attack)),
                NonWaterCount = enemies.Count(c => c.Attribute != 0 && !c.HasAttribute(CardAttribute.Water)),
                EnemySets = Enemy.GetSpells().Count(c => c.IsFacedown()),
                Search = DefaultCheckWhetherBotCanSearch(),
                Maxx = enemyResolvedEffectIdList.Contains(_CardId.MaxxC),
                Fuwalos = enemyResolvedEffectIdList.Contains(_CardId.MulcharmyFuwalos),
                Purulia = enemyResolvedEffectIdList.Contains(_CardId.MulcharmyPurulia),
                Brionac = Bot.HasInExtra(CardId.Brionac), Ark = Bot.HasInExtra(CardId.Ark),
                WhiteAura = Bot.HasInExtra(CardId.WhiteAuraWhale)
                    && ValidReveal(CardId.WhiteAuraWhale, CardType.Synchro, NamedCard.Get(CardId.Whale).Level + 1)
                    && NamedCard.Get(CardId.WhiteAuraWhale).Race == NamedCard.Get(CardId.Whale).Race,
                DarkArk = Bot.HasInExtra(CardId.DarkArk), OpposingUmi = Enemy.GetSpells().Any(IsUmi),
                OwnAttack = Bot.HasInSpellZone(CardId.StealthAttack), OwnReef = Bot.HasInSpellZone(CardId.Reef),
                BanishSpell = DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.Deck),
                BanishMonster = DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand),
                Drain = Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true),
                Necrovalley = NecrovalleyActive(),
                Winda = live.Any(c => c.IsCode((int)Floodgate.ElShaddollWinda)),
                NoSpecial = live.Any(c => c.IsCode((int)Floodgate.FossilDynaPachycephalo, (int)Floodgate.VanitysFiend,
                    (int)Floodgate.BarrierStatueoftheDrought, (int)Floodgate.BarrierStatueoftheHeavens,
                    (int)Floodgate.BarrierStatueoftheInferno, (int)Floodgate.BarrierStatueoftheStormwinds,
                    (int)Floodgate.BarrierStatueoftheAbyss) || (c.Controller == 1 && c.IsCode((int)Floodgate.VanitysRuler))),
                NoDeckSummon = Bot.HasInSpellZone(_CardId.DeckLockdown, true, true)
                    || Enemy.HasInSpellZone(_CardId.DeckLockdown, true, true),
                WaterOnly = _reefTurns > 0,
                DisabledColumns = Enumerable.Range(0, 5).Count(i => Bot.SpellZone[i] == null
                    && infiniteImpermanenceNegatedColumns.Contains(i))
            };
            var position = new Position
            {
                Rules = rules, Used = _used, Summons = _summons, Specials = _specials,
                Hand = Bot.Hand.Select(c => c.Id).ToList(), Deck = new List<int>(),
                Grave = Bot.Graveyard.Select(c => c.Id).ToList(), Set = new List<int>(),
                Spaces = Bot.MonsterZone.Take(5).Count(c => c == null),
                Backrow = 5 - Bot.GetSpellCountWithoutField(),
                Ocean = Bot.HasInSpellZone(CardId.Ocean, true, true),
                Sea = Bot.HasInSpellZone(CardId.SeaStealthII, true, true),
                OtherUmi = Bot.GetSpells().Any(c => IsUmi(c) && !c.IsCode(CardId.SeaStealthII)
                    && (!c.IsCode(CardId.Ocean) || c.IsDisabled())),
                Bodies = own.Select(c => new Body
                {
                    Id = c.Id, Code = c.CurrentCode, Type = c.Type, Level = c.Level, Power = c.Attack,
                    Live = c.IsFaceup() && !DefaultCheckWhetherCardIsNegated(c), Main = c.Sequence < 5,
                    FaceUp = c.IsFaceup(), Water = c.HasAttribute(CardAttribute.Water),
                    // Stumbling has already resolved for these monsters. Bog
                    // instead checks the turn each monster was summoned.
                    // After Whale resolves, include surviving attackers the
                    // current menu actually allows us to turn back to attack.
                    CanAttack = !c.Attacked && (!bog || !_summonedThisTurn.Contains(c))
                        && (c.IsAttack() || (_directAttack && c.IsFaceup() && menu.ReposableCards.Contains(c)))
                }).ToList()
            };
            rules.InitialOceans = position.Ocean ? 1 : 0;
            foreach (int id in MainCounts.Keys)
            {
                rules.Printed[id] = NamedCard.Get(id);
                position.Deck.AddRange(Enumerable.Repeat(id, Math.Max(0, Bot.GetCardCountInDeck(id))));
                if (DefaultCheckWhetherCardIdIsNegated(id))
                    rules.Negated.Add(id);
            }
            foreach (var card in Bot.Hand.Where(c => Waters.Contains(c.Id)))
            {
                if (card.Level > 0)
                    rules.Levels[card.Id] = card.Level;
                if (card.Attribute != 0 && !card.HasAttribute(CardAttribute.Water))
                    rules.NonWater.Add(card.Id);
            }
            for (int i = 0; i < menu.ActivableCards.Count && i < menu.ActivableDescs.Count; i++)
            {
                ClientCard card = menu.ActivableCards[i];
                if (!MainEffect(card, menu.ActivableDescs[i]))
                    continue;
                rules.Offers.Add(new Move(card.Id, card.Location));
                if (card.Location == CardLocation.SpellZone)
                    position.Set.Add(card.Id);
            }
            foreach (ClientCard card in menu.SummonableCards.Where(c => c.Controller == 0 && c.Location == CardLocation.Hand))
                rules.Offers.Add(new Move(ExecutorType.Summon, card.Id, card.Location));
            foreach (ClientCard card in menu.SpecialSummonableCards.Where(c => c.Controller == 0 && c.IsCode(CardId.Penguin)))
                rules.Offers.Add(new Move(ExecutorType.SpSummon, card.Id, card.Location));
            rules.ReefFinish = ReefAttackWindow(position, menu);
            rules.TachyonWhale = rules.Battle && !rules.NewAttackBlocked && !rules.GravityBind && !rules.Drain
                && rules.Search && !rules.NoDeckSummon && !rules.BanishSpell && rules.EnemyCount == 1
                && enemies.Count == 1 && enemies[0].HasType(CardType.Normal)
                && ((position.Have(CardId.Tachyon) && position.Hand.Contains(CardId.Gagagigo))
                    || !position.Available(Use.Tachyon))
                && !Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, (int)Floodgate.LevelLimitAreaB,
                    (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords, (int)Floodgate.Lose1Turn }, true, true)
                && rules.EnemyLife <= rules.Printed[CardId.Jellyfish].Attack + rules.Printed[CardId.Gagagigo].Attack
                    + rules.Printed[CardId.Whale].Attack + 3 * 200;
            return position;
        }

        private bool ReefAttackWindow(Position p, MainPhase menu)
        {
            // Search Reef for the next turn only if the existing pair needs
            // Whale to bypass a visible blocker. Never count Reef's new bodies.
            Conditions r = p.Rules;
            if (!r.NewAttackBlocked || !r.Battle || _directAttack || r.EnemyCount != 1 || r.EnemyLife <= 0
                || !p.Ocean || p.Sea || r.OwnAttack || p.Hand.Contains(CardId.StealthAttack)
                || p.Bodies.Count != 2 || !p.Live(CardId.Kairyu) || !p.Bodies.Any(m => m.Id == CardId.Gagagigo)
                || !p.CanSpecial || p.Spaces < 2 || r.NoDeckSummon || r.BanishSpell || r.Drain
                || !p.Ready(CardId.Reef) || !p.Ready(CardId.SeaStealthII) || !p.Ready(CardId.Whale)
                || !p.Deck.Contains(CardId.Whale) || p.Backrow - r.DisabledColumns < (r.OwnReef ? 1 : 2)
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, (int)Floodgate.GravityBind,
                    (int)Floodgate.LevelLimitAreaB, (int)Floodgate.AntiSpellFragrance, (int)Floodgate.RoyalDecree,
                    (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords, (int)Floodgate.Lose1Turn }, true, true))
                return false;
            var blockers = Enemy.GetFaceupMonsters();
            var pair = Bot.GetFaceupMonsters();
            if (blockers.Count != 1 || !blockers[0].HasType(CardType.Normal) || pair.Count != 2
                || pair.Any(c => c.Attacked || !c.HasAttribute(CardAttribute.Water) || c.Attack <= 0))
                return false;
            if (r.OwnReef)
            {
                // Recheck the surviving attackers before searching the payment.
                // Stumbling may have left both in Defense Position.
                if (!r.Offers.Any(m => m.Source == CardId.SeaStealthII || (m.Source == CardId.Kairyu
                    && p.Available(Use.Kairyu) && r.Search && p.Deck.Contains(CardId.SeaStealthII)))
                    || pair.Any(c => _summonedThisTurn.Contains(c) || (!c.IsAttack() && !menu.ReposableCards.Contains(c))))
                    return false;
            }
            else if (!pair.All(_summonedThisTurn.Contains))
                return false;
            return pair.Max(c => c.Attack) < r.EnemyLife && pair.Sum(c => c.Attack) >= r.EnemyLife
                && BattleDamageEstimate(pair, blockers) < r.EnemyLife;
        }

        // Generate alternatives only from isolated facts. Future moves are hypotheses.
        // The first step also has to occur in the engine's current idle menu.
        private static IEnumerable<Move> Expand(Position p, CancellationToken token)
        {
            Conditions r = p.Rules;
            bool search = r.Search;
            bool dragon = p.Live(CardId.Kairyu);
            bool jelly = p.Live(CardId.Jellyfish);
            if (!p.Ocean && p.CanUseSpell(CardId.Ocean))
                yield return Spell(p, CardId.Ocean);
            if (!p.Sea && p.CanUseSpell(CardId.SeaStealthII))
                yield return Spell(p, CardId.SeaStealthII);
            if (search && !p.Ocean && !p.Have(CardId.Ocean) && p.Deck.Contains(CardId.Ocean))
            {
                if (p.CanUseSpell(CardId.Terraforming))
                    yield return Spell(p, CardId.Terraforming, CardId.Ocean);
                if (p.Hand.Contains(CardId.Atlantis) && p.Ready(CardId.Atlantis) && !r.BanishMonster)
                    yield return new Move(CardId.Atlantis, CardLocation.Hand, CardId.Ocean);
            }
            if (search && dragon && p.Available(Use.Kairyu))
            {
                foreach (int id in Support)
                {
                    if (p.Deck.Contains(id))
                        yield return new Move(CardId.Kairyu, CardLocation.MonsterZone, id);
                }
            }
            if (search && p.CanUseSpell(CardId.Sonar) && p.Available(Use.Sonar))
            {
                foreach (int id in SonarTargets)
                {
                    if (!p.Deck.Contains(id))
                        continue;
                    if (p.Umi && p.CanSpecial && !r.NoDeckSummon && p.Deck.Contains(CardId.Gagagigo)
                        && id != CardId.Gagagigo)
                    {
                        Move sonar = Spell(p, CardId.Sonar, id);
                        sonar.SummonNormal = true;
                        yield return sonar;
                    }
                    yield return Spell(p, CardId.Sonar, id);
                }
            }
            if (p.CanSpecial && p.Hand.Contains(CardId.Penguin) && !p.Bodies.Any(m => m.FaceUp)
                && (!r.WaterOnly || !r.NonWater.Contains(CardId.Penguin)))
                yield return new Move(ExecutorType.SpSummon, CardId.Penguin, CardLocation.Hand);
            if (search && p.Live(CardId.Penguin) && p.Available(Use.Penguin))
            {
                bool findDragon = r.Brionac && !dragon && !p.Hand.Contains(CardId.Kairyu) && p.Deck.Contains(CardId.Kairyu);
                foreach (int pay in p.Hand.Distinct())
                {
                    if (PenguinWhaleFinish(p, pay))
                        yield return new Move(CardId.Penguin, CardLocation.MonsterZone, CardId.Whale)
                        {
                            Payment = pay, PayFrom = CardLocation.Hand, Reveal = CardId.WhiteAuraWhale, SetPenguin = true
                        };
                    if (!findDragon)
                        continue;
                    bool keepFaceUp = p.CanSummonKraken && p.Hand.Contains(CardId.Kraken) && pay != CardId.Kraken
                        || (p.Umi && r.OwnAttack && p.Bodies.Count == 1);
                    yield return new Move(CardId.Penguin, CardLocation.MonsterZone, CardId.Kairyu)
                    {
                        Payment = pay, PayFrom = CardLocation.Hand, Reveal = CardId.Brionac, SetPenguin = !keepFaceUp
                    };
                }
            }
            if (search && p.CanUseSpell(CardId.Tachyon) && p.Available(Use.Tachyon))
            {
                foreach (int id in Waters)
                {
                    int level = r.Printed[id].Level;
                    int reveal = level == 4 && r.Ark ? CardId.Ark : level == 5 && r.DarkArk ? CardId.DarkArk : 0;
                    if (reveal == 0 || !p.Deck.Contains(id))
                        continue;
                    foreach (int pay in p.Hand.Distinct())
                    {
                        if (token.IsCancellationRequested)
                            yield break;
                        if (pay == id || (pay == CardId.Tachyon && !p.Set.Contains(pay) && p.Hand.Count(c => c == pay) < 2))
                            continue;
                        Move tachyon = Spell(p, CardId.Tachyon, id);
                        tachyon.Payment = pay;
                        tachyon.PayFrom = CardLocation.Hand;
                        tachyon.Reveal = reveal;
                        yield return tachyon;
                    }
                }
            }
            if (jelly && p.Available(Use.Jellyfish) && p.CanSpecial && !r.BanishSpell)
            {
                foreach (int id in Waters)
                {
                    if (!p.Hand.Contains(id) || r.NonWater.Contains(id))
                        continue;
                    if (p.Deck.Contains(CardId.Ocean))
                        yield return SendUmi(id, CardId.Ocean, CardLocation.Deck);
                    if (p.Hand.Contains(CardId.Ocean))
                        yield return SendUmi(id, CardId.Ocean, CardLocation.Hand);
                    if (p.Ocean && p.Sea)
                    {
                        yield return SendUmi(id, CardId.Ocean, CardLocation.SpellZone);
                        yield return SendUmi(id, CardId.SeaStealthII, CardLocation.SpellZone);
                    }
                    else if (id == CardId.Kairyu && CanReplaceLastUmi(p))
                        yield return SendUmi(id, p.Ocean ? CardId.Ocean : CardId.SeaStealthII, CardLocation.SpellZone);
                }
            }
            if (!p.Available(Use.Normal))
                yield break;
            foreach (int id in Waters)
            {
                if (!p.Hand.Contains(id) || token.IsCancellationRequested)
                    continue;
                int level = p.Level(id);
                int needed = level > 6 ? 2 : level > 4 ? 1 : 0;
                var summon = new Move(ExecutorType.Summon, id, CardLocation.Hand);
                if (needed == 0)
                {
                    if (p.Spaces > 0)
                        yield return summon;
                    continue;
                }
                // Do not assume a live lock or unused negate is expendable.
                var spare = p.Bodies.Where(m => m.Main && m.Id != 0 && (!m.Live || m.Id == CardId.Penguin
                    || m.Id == CardId.Gagagigo || m.Id == CardId.Atlantis || m.Id == CardId.Kraken
                    || (m.Id == CardId.Jellyfish && !p.Umi)))
                    .OrderBy(m => m.Live).ThenBy(m => m.Power).Take(needed).ToList();
                // A modeled Raiho tribute must not outscore the pending
                // Reef finish by spending one of its two original attackers.
                if (spare.Count < needed || (id == CardId.Raiho && r.ReefFinish && r.OwnReef
                    && spare.Any(c => c.Id == CardId.Gagagigo)))
                    continue;
                summon.Payment = spare[0].Id;
                summon.SecondTribute = needed == 2 ? spare[1].Id : 0;
                summon.PayFrom = CardLocation.MonsterZone;
                yield return summon;
            }
        }

        private static Move Spell(Position p, int source, int target = 0)
        {
            return new Move(source, p.Set.Contains(source) ? CardLocation.SpellZone : CardLocation.Hand, target);
        }

        private static bool PenguinWhaleFinish(Position p, int payment)
        {
            Conditions r = p.Rules;
            if (!r.WhiteAura || !r.Battle || r.First || r.EnemyLife <= 0
                || !p.Ocean || r.Drain || r.MonsterNegate || !p.Ready(CardId.Whale) || !p.Deck.Contains(CardId.Whale))
                return false;
            // On an open field a lone Penguin can turn the unused Normal
            // Summon into a direct attack when Dragon alone falls short.
            if (r.EnemyCount == 0)
                return p.Bodies.Count == 1 && p.Available(Use.Normal) && !r.NewAttackBlocked && !r.GravityBind
                    && p.Level(CardId.Whale) == 6 && !r.NonWater.Contains(CardId.Whale)
                    && r.Printed[CardId.Kairyu].Attack + 200 < r.EnemyLife
                    && r.Printed[CardId.Whale].Attack + 200 >= r.EnemyLife;
            // Ocean reduces Mega Fortress Whale to one tribute. Penguin can
            // pay that tribute even after turning face-down during resolution.
            int power = r.GravityBind && p.Level(CardId.Whale) >= 4 ? 0 : r.Printed[CardId.Whale].Attack + 200;
            power += p.Bodies.Where(m => m.Water && m.CanAttack && m.Id != CardId.Penguin
                && (!r.GravityBind || m.Level < 4)).Sum(m => Math.Max(0, m.Power));
            if (p.Available(Use.Normal) && power >= r.EnemyLife)
                return true;
            // A second Ocean in the Deck lets Jellyfish summon Whale without
            // switching off the direct attacks. Reserve Jellyfish at discard.
            if (!p.CanSpecial || !p.Available(Use.Jellyfish) || r.BanishSpell || !p.Deck.Contains(CardId.Ocean))
                return false;
            if (p.Live(CardId.Jellyfish))
                return power >= r.EnemyLife;
            return p.Available(Use.Normal) && p.Spaces >= 2 && p.Ready(CardId.Jellyfish)
                && p.Hand.Count(id => id == CardId.Jellyfish) > (payment == CardId.Jellyfish ? 1 : 0)
                && power + r.Printed[CardId.Jellyfish].Attack + 200 >= r.EnemyLife;
        }

        private static bool CanReplaceLastUmi(Position p)
        {
            // Only risk the field after the Normal Summon and cheaper Ocean payments are gone.
            if ((!p.Ocean && !p.Sea) || p.Available(Use.Normal) || p.Live(CardId.Kairyu)
                || p.Deck.Contains(CardId.Ocean) || p.Have(CardId.Ocean) || !p.Ready(CardId.Kairyu)
                || !p.Ready(CardId.SeaStealthII) || p.Rules.Drain || p.Rules.MonsterNegate || p.Rules.SpellNegate)
                return false;
            // Sea Stealth II is Umi on the field. Sending it opens its own replacement slot.
            if (p.Set.Contains(CardId.SeaStealthII))
                return true;
            if (!p.Sea && p.Backrow <= p.Rules.DisabledColumns)
                return false;
            return p.Hand.Contains(CardId.SeaStealthII) || (p.Rules.Search && p.Available(Use.Kairyu)
                && p.Deck.Contains(CardId.SeaStealthII));
        }

        private static Move SendUmi(int target, int payment, CardLocation location)
        {
            return new Move(CardId.Jellyfish, CardLocation.MonsterZone, target)
            {
                Payment = payment, PayFrom = location
            };
        }

        private static void Deploy(Position p, int id, bool special, bool fromDeck)
        {
            var r = p.Rules;
            NamedCard card = r.Printed[id];
            bool water = fromDeck || !r.NonWater.Contains(id);
            if (fromDeck)
                p.Deck.Remove(id);
            else
                p.Hand.Remove(id);
            bool tuner = special && id == CardId.Penguin && p.Bodies.All(m => !m.FaceUp);
            p.Bodies.Add(new Body
            {
                Id = id, Code = id, Type = card.Type | (tuner ? (int)CardType.Tuner : 0),
                Level = p.Level(id), Power = card.Attack + (p.Ocean && water ? 200 : 0),
                Live = !r.Drain && p.Ready(id), Main = true, FaceUp = true, Water = water,
                CanAttack = id != CardId.Penguin && !r.NewAttackBlocked
            });
            p.Spaces--;
            p.Summons++;
            if (special)
                p.Specials++;
            if ((special && r.Maxx) || (fromDeck && r.Fuwalos) || (!fromDeck && r.Purulia))
            {
                // A direct reduced summon keeps the same lock without a draw.
                // Further give-aways are less attractive behind an existing lock.
                p.Exposure += (p.Ocean || p.Have(CardId.Ocean)) && (p.Live(CardId.Kairyu)
                    || p.Hand.Contains(CardId.Kairyu)) ? 280 : 115;
            }
            if (p.Summons >= 5 && !(p.Live(CardId.Jellyfish) && p.Umi && p.Available(Use.Negate)))
                p.Exposure += 135;
        }

        private static void PayTribute(Position p, int id)
        {
            if (id == 0)
                return;
            int index = p.Bodies.FindIndex(m => m.Main && m.Id == id && !m.Live);
            if (index < 0)
                index = p.Bodies.FindIndex(m => m.Main && m.Id == id);
            p.Bodies.RemoveAt(index);
            p.Spaces++;
            if (!p.Rules.BanishMonster)
                p.Grave.Add(id);
        }

        private static void SetOcean(Position p, bool enabled)
        {
            p.Ocean = enabled;
            int change = enabled ? 1 : -1;
            for (int i = 0; i < p.Bodies.Count; i++)
            {
                Body body = p.Bodies[i];
                if (!body.Water || !body.FaceUp)
                    continue;
                if (body.Level > 0 && (body.Type & (int)(CardType.Xyz | CardType.Link)) == 0)
                    body.Level = Math.Max(1, body.Level - change);
                body.Power += 200 * change;
                p.Bodies[i] = body;
            }
        }

        // Apply costs before the expected benefit. No prediction is ever written to Duel.
        private static Position Resolve(Position original, Move move)
        {
            Position p = original.Copy();
            int id = move.Source;
            p.Exposure += 2;
            if (move.Kind == ExecutorType.Summon || move.Kind == ExecutorType.SpSummon)
            {
                if (move.Kind == ExecutorType.Summon)
                {
                    if (id == CardId.Jellyfish && (p.Ocean || p.Have(CardId.Ocean))
                        && p.Hand.Contains(CardId.Kairyu) && p.Rules.MonsterNegate)
                        p.Exposure += 325;
                    p.Used |= Use.Normal;
                    PayTribute(p, move.Payment);
                    PayTribute(p, move.SecondTribute);
                    if (id == CardId.Jellyfish && (!p.Hand.Contains(CardId.Kairyu) || p.Hand.Contains(CardId.Ocean)))
                        p.Exposure += 8;
                }
                Deploy(p, id, move.Kind == ExecutorType.SpSummon, false);
                return p;
            }
            if (move.From == CardLocation.Hand)
                p.Hand.Remove(id);
            if (move.From == CardLocation.SpellZone)
            {
                p.Set.Remove(id);
                p.Backrow++;
            }
            if (id == CardId.Ocean)
            {
                // A spare search can draw a visible spell negate before the only
                // field spell. Preserve the normal summon for a reduced Dragon.
                if (p.Rules.SpellNegate && p.Hand.Contains(CardId.Kairyu) && p.Rules.Search
                    && p.Available(Use.Sonar) && p.CanUseSpell(CardId.Sonar) && SonarTargets.Any(p.Deck.Contains))
                    p.Exposure += 170;
                SetOcean(p, true);
                return p;
            }
            if (id == CardId.SeaStealthII)
            {
                p.Sea = true;
                p.Backrow--;
                return p;
            }
            if (id == CardId.Jellyfish)
            {
                p.Used |= Use.Jellyfish;
                if (move.PayFrom == CardLocation.Deck)
                    p.Deck.Remove(move.Payment);
                else if (move.PayFrom == CardLocation.Hand)
                    p.Hand.Remove(move.Payment);
                else if (move.Payment == CardId.Ocean)
                    SetOcean(p, false);
                else
                {
                    p.Sea = false;
                    p.Backrow++;
                }
                p.Grave.Add(move.Payment);
                Deploy(p, move.Target, true, false);
                return p;
            }
            if (id == CardId.Penguin)
            {
                p.Used |= Use.Penguin | Use.WaterExtra;
                p.Hand.Remove(move.Payment);
                if (move.SetPenguin)
                {
                    int slot = p.Bodies.FindIndex(m => m.Live && m.Id == CardId.Penguin);
                    Body penguin = p.Bodies[slot];
                    penguin.Live = penguin.FaceUp = penguin.CanAttack = false;
                    penguin.Type = p.Rules.Printed[CardId.Penguin].Type;
                    p.Bodies[slot] = penguin;
                }
                bool spell = p.Rules.Printed.ContainsKey(move.Payment)
                    && p.Rules.Printed[move.Payment].HasType(CardType.Spell | CardType.Trap);
                if (spell ? !p.Rules.BanishSpell : !p.Rules.BanishMonster)
                    p.Grave.Add(move.Payment);
            }
            else if (id == CardId.Kairyu)
                p.Used |= Use.Kairyu;
            else if (id == CardId.Atlantis || !p.Rules.BanishSpell)
                p.Grave.Add(id);
            p.Deck.Remove(move.Target);
            p.Hand.Add(move.Target);
            if (id == CardId.Tachyon)
            {
                // Top-decking is part of resolution. Never credit an unknown next draw.
                p.Used |= Use.Tachyon | Use.XyzExtra;
                // If we can already deploy a searched Dragon, avoid relying on an
                // unprotected discard effect to find it after our search is gone.
                if (p.Ocean && !p.Live(CardId.Kairyu) && !p.Hand.Contains(CardId.Kairyu)
                    && p.Deck.Contains(CardId.Kairyu) && p.Rules.DarkArk && p.Available(Use.Normal)
                    && (p.Hand.Contains(CardId.Penguin) || p.Live(CardId.Penguin)))
                    p.Exposure += 260;
                p.Hand.Remove(move.Payment);
                p.Deck.Add(move.Payment);
            }
            if (id == CardId.Sonar)
            {
                p.Used |= Use.Sonar;
                if (!p.Hand.Contains(CardId.Kairyu) && !p.Live(CardId.Kairyu) && p.Live(CardId.Penguin)
                    && p.Available(Use.Penguin) && p.Rules.Brionac && p.Deck.Contains(CardId.Kairyu))
                    p.Exposure += 90;
                if (move.SummonNormal)
                    Deploy(p, CardId.Gagagigo, true, true);
            }
            return p;
        }

        // Score stopping here at every depth. The protection line has an exposed
        // window until the opposing turn. Discount it unless we can actually set
        // a second response, have a recoverable Umi and expect an empty board.
        private static int Evaluate(Position p)
        {
            Conditions r = p.Rules;
            bool dragon = p.Live(CardId.Kairyu);
            bool jelly = p.Live(CardId.Jellyfish);
            bool whale = p.Live(CardId.Whale);
            int slots = p.Backrow;
            bool attack = r.OwnAttack || (p.Hand.Contains(CardId.StealthAttack) && slots-- > 0);
            bool cover = slots > 0 && (p.Hand.Contains(CardId.InfiniteImpermanence)
                || (p.Hand.Contains(CardId.CalledByTheGrave) && !r.BanishMonster));
            bool recover = !p.Umi && attack && !r.Necrovalley && (p.Grave.Contains(CardId.Ocean)
                || (p.Grave.Contains(CardId.SeaStealthII) && slots > 0));
            bool protectedStart = recover && cover && r.First && r.EnemyCount == 0 && r.EnemySets == 0;
            bool reef = r.OwnReef || (p.Hand.Contains(CardId.Reef) && slots > 0);
            int score = -p.Exposure;
            if (dragon)
            {
                score += 200;
                if (p.Umi)
                    score += 510 + 95 * Math.Max(0, r.NonWaterCount - 1);
                else if (recover)
                    score += protectedStart ? 480 : 325;
            }
            if (jelly)
            {
                score += 68;
                if (p.Available(Use.Negate))
                    score += p.Umi ? 190 : protectedStart ? 164 : recover ? 100 : 0;
            }
            if (p.Ocean)
                score += 52;
            if (p.Sea)
                score += 34 + (p.Bodies.Count > 0 ? 10 : 0);
            if (attack && (p.Umi || recover))
                score += 110 + (p.Bodies.Any(m => m.Water && m.FaceUp && r.Printed.ContainsKey(m.Id)
                    && r.Printed[m.Id].Level >= 5) ? 42 : 0);
            if (reef && !r.NoSpecial && !r.BanishSpell && p.Spaces > 0 && p.Umi)
            {
                int extensions = SonarTargets.Count(id => !p.Live(id) && (p.Deck.Contains(id) || p.Hand.Contains(id)));
                if (attack || (p.Ocean && p.Sea))
                    score += 92 * Math.Min(Math.Min(2, extensions), p.Spaces);
                else
                    score += 18;
                // Keep both attackers and Ocean. Reserve the second search for
                // Sea Stealth II, then require it to resolve before paying Reef.
                if (r.ReefFinish && dragon && p.Ocean && p.Bodies.Any(m => m.Id == CardId.Gagagigo)
                    && p.Spaces >= 2 && p.Deck.Contains(CardId.Whale)
                    && (r.OwnReef ? p.Sea : p.Deck.Contains(CardId.SeaStealthII) && p.Backrow - r.DisabledColumns >= 2))
                    score += 180;
            }
            if (whale)
                score += 98;
            if (p.Live(CardId.Raiho))
                score += 88;
            if (p.Live(CardId.Kraken))
                score += 42;
            int power = 0;
            foreach (Body body in p.Bodies)
            {
                if (body.FaceUp)
                    score += Math.Max(0, body.Power) / 42;
                // Gravity Bind checks the current Level, so Ocean can free a
                // Level 3 Jellyfish while Mega itself still cannot attack.
                if (body.CanAttack && body.Water && (!r.GravityBind || body.Level < 4))
                    power += Math.Max(0, body.Power);
            }
            if (r.Battle && (r.EnemyCount == 0 || (whale && p.Umi)))
            {
                score += power / 65;
                if (r.EnemyLife > 0 && power >= r.EnemyLife)
                    score += 2500;
            }
            if (r.EnemyPower >= r.Life && r.Life > 0 && p.Bodies.Count == 0)
                score -= 190;
            // Keep card advantage and live interruptions instead of blindly using
            // every once-per-turn effect. Duplicate starters have less follow-up.
            foreach (int id in p.Hand.Distinct())
            {
                if (id == CardId.AshBlossomJoyousSpring || id == CardId.InfiniteImpermanence
                    || id == CardId.CalledByTheGrave)
                    score += 74;
                else if (id == CardId.Kraken && p.Umi && p.CanSummonKraken
                    && p.Bodies.Any(m => m.FaceUp && m.Water
                    && m.Code != CardId.Kraken && (!m.Live || (m.Id != CardId.Kairyu && m.Id != CardId.Jellyfish))))
                    score += r.EnemyCount > 0 ? 105 : 59;
                else if (id == CardId.Kairyu || id == CardId.Jellyfish || id == CardId.Sonar)
                    score += 36;
                else if (id == CardId.Gagagigo || id == CardId.Raiho)
                    score += 3;
                else if (id == CardId.Atlantis && !p.Umi && p.Deck.Contains(CardId.Ocean))
                    score += 34;
                else
                    score += 13;
            }
            score += p.Hand.Count * 5;
            if (p.Available(Use.Normal))
                score += 7;
            return score;
        }

        private static bool TachyonWhaleSetup(Position p)
        {
            // Tachyon returns Giga to the Deck during resolution. Sonar can
            // summon it from there without waiting to draw the top card.
            if (!p.Rules.TachyonWhale || p.Available(Use.Tachyon) || !p.Available(Use.Jellyfish)
                || !p.CanSpecial || !p.Ready(CardId.Jellyfish) || !p.Ready(CardId.Whale) || !p.Deck.Contains(CardId.Ocean))
                return false;
            bool jelly = p.Live(CardId.Jellyfish);
            bool giga = p.Live(CardId.Gagagigo);
            if ((!jelly && (!p.Available(Use.Normal) || !p.Hand.Contains(CardId.Jellyfish)))
                || p.Spaces < 1 + (jelly ? 0 : 1) + (giga ? 0 : 1))
                return false;
            // Keep a second Ocean for Jellyfish if Warrior must find the field.
            if (!p.Ocean && !p.CanUseSpell(CardId.Ocean) && (!p.Hand.Contains(CardId.Atlantis)
                || !p.Ready(CardId.Atlantis) || p.Rules.BanishMonster || p.Deck.Count(id => id == CardId.Ocean) < 2))
                return false;
            return giga ? p.Hand.Contains(CardId.Whale)
                : p.Available(Use.Sonar) && p.CanUseSpell(CardId.Sonar)
                    && p.Deck.Contains(CardId.Gagagigo) && p.Deck.Contains(CardId.Whale);
        }

        private sealed class Node
        {
            public Position State;
            public Decision Start;
            public int Score;
            public bool WhaleSetup;
        }

        private static Decision Search(Position root, Stopwatch clock, CancellationToken token)
        {
            const int depthLimit = 10, width = 32, perDepth = 384, nodeLimit = 2600;
            int visited = 0;
            var best = new Decision { Score = Evaluate(root) };
            var frontier = new List<Node> { new Node { State = root } };
            for (int depth = 0; depth < depthLimit && frontier.Count != 0; depth++)
            {
                var next = new List<Node>();
                foreach (var node in frontier)
                {
                    if (next.Count >= perDepth)
                        break;
                    foreach (var move in Expand(node.State, token))
                    {
                        if (token.IsCancellationRequested || clock.ElapsedMilliseconds >= BudgetMs || ++visited > nodeLimit)
                            return best;
                        if (depth == 0 && !root.Rules.Offers.Any(o => o.Matches(move.Kind, move.Source, move.From)))
                            continue;
                        Position after = Resolve(node.State, move);
                        int score = Evaluate(after);
                        var start = node.Start ?? new Decision { First = move, Predicted = after };
                        if (score > best.Score)
                        {
                            best = start;
                            best.Score = score;
                        }
                        next.Add(new Node
                        {
                            Start = start, State = after, Score = score,
                            WhaleSetup = move.Reveal == CardId.WhiteAuraWhale || TachyonWhaleSetup(after)
                        });
                        if (next.Count >= perDepth)
                            break;
                    }
                }
                if (token.IsCancellationRequested || clock.ElapsedMilliseconds >= BudgetMs)
                    break;
                // Retain possible Whale finishes through the next expansion.
                // Score the damage only after modeling the actual summons.
                frontier = next.OrderByDescending(n => n.WhaleSetup).ThenByDescending(n => n.Score).Take(width).ToList();
            }
            return best;
        }

        private const int BudgetMs = 180;

        private Decision Plan(MainPhase menu)
        {
            var clock = Stopwatch.StartNew();
            using (var request = new CancellationTokenSource())
            {
                lock (_requestLock)
                {
                    if (_disconnected)
                        return null;
                    _request = request;
                }
                bool entered = false;
                try
                {
                    request.CancelAfter(BudgetMs);
                    if (!ValidateDeck())
                        return null;
                    Position root = Capture(menu);
                    if (_expected != null)
                    {
                        bool matched = SameOutcome(_expected, root);
                        Logger.DebugWriteLine(matched ? "[Kairyu-Shin] Observed planned outcome." : "[Kairyu-Shin] Outcome changed. Replanning.");
                        _expected = null;
                    }
                    int remaining = BudgetMs - (int)clock.ElapsedMilliseconds;
                    if (remaining <= 0 || !SearchSlots.Wait(remaining, request.Token))
                        return null;
                    entered = true;
                    Decision result = Search(root, clock, request.Token);
                    Move finish = KrakenOceanFinish(root, result.First);
                    if (finish == null && result.First == null)
                        finish = JellyfishForShark(root);
                    if (finish != null)
                    {
                        result.First = finish;
                        result.Predicted = Resolve(root, finish);
                        result.Score = Evaluate(result.Predicted);
                    }
                    if (request.IsCancellationRequested || clock.ElapsedMilliseconds >= BudgetMs)
                        return null;
                    return result;
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
                finally
                {
                    if (entered)
                        SearchSlots.Release();
                    lock (_requestLock)
                        _request = null;
                }
            }
        }

        private static bool SameOutcome(Position predicted, Position observed)
        {
            return predicted.Ocean == observed.Ocean && predicted.Sea == observed.Sea
                && predicted.Spaces == observed.Spaces && predicted.Backrow == observed.Backrow
                && predicted.Rules.Search == observed.Rules.Search
                && predicted.Hand.OrderBy(i => i).SequenceEqual(observed.Hand.OrderBy(i => i))
                && predicted.Deck.OrderBy(i => i).SequenceEqual(observed.Deck.OrderBy(i => i))
                && predicted.Grave.OrderBy(i => i).SequenceEqual(observed.Grave.OrderBy(i => i))
                && predicted.Bodies.Select(m => m.Live ? m.Id : -m.Id).OrderBy(i => i)
                    .SequenceEqual(observed.Bodies.Select(m => m.Live ? m.Id : -m.Id).OrderBy(i => i));
        }

        private bool TryPlan(Func<bool> fallback)
        {
            if (_disconnected || Card == null || Card.Controller != 0)
                return false;
            if (Duel.Player != 0 || Duel.CurrentChain.Count != 0 || Duel.SolvingChainIndex != 0
                || (Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2)
                || AI.SelectingEffectYn || CurrentTiming != -1)
                return fallback();
            if (Type == ExecutorType.Activate && !MainEffect(Card, ActivateDescription))
                return false;
            if (_menu != Duel.MainPhase)
            {
                _menu = Duel.MainPhase;
                _decision = Plan(_menu);
            }
            if (_decision == null)
                return !_disconnected && fallback();
            Move move = _decision.First;
            if (move == null || !move.Matches(Type, Card.Id, Card.Location))
                return false;
            // No speculative queues. Keep the payment and search target only for
            // the accepted action, then bind them to its actual chain index.
            _pending = _decision;
            _link = 0;
            if (move.Kind != ExecutorType.Activate)
                _expected = _decision.Predicted;
            Logger.DebugWriteLine("[Kairyu-Shin] Chose " + move.Kind + " " + move.Source + " target " + move.Target
                + " payment " + move.Payment + " from " + move.PayFrom + " score " + _decision.Score);
            _decision = null;
            _menu = null;
            return true;
        }

        private void RetireMenu()
        {
            lock (_requestLock)
            {
                if (_request != null)
                    _request.Cancel();
                _menu = null;
                _decision = null;
            }
        }

        private void ResetAction()
        {
            RetireMenu();
            _pending = null;
            _removalFinisher = null;
            _removalTargets = null;
            _gungnirCosts = null;
            _link = 0;
        }

        private void OnDisconnected(Exception error)
        {
            lock (_requestLock)
                _disconnected = true;
            ResetAction();
            _expected = null;
        }

        public override void OnNewPhase()
        {
            base.OnNewPhase();
            if (Duel.Phase == DuelPhase.BattleStart)
                ResetAttacks();
            ResetAction();
            _expected = null;
        }

        public override void OnSummoning()
        {
            base.OnSummoning();
            if (Duel.LastSummonPlayer == 0)
            {
                _used |= Use.Normal;
                _summons++;
                RecordSummons();
            }
            ResetAction();
        }

        private int RecordSummons()
        {
            int own = 0;
            foreach (var card in Duel.SummoningCards.Where(c => c != null && c.Controller == 0))
            {
                _summonedThisTurn.Add(card);
                own++;
            }
            return own;
        }

        public override void OnSpSummoned()
        {
            base.OnSpSummoned();
            int own = RecordSummons();
            _summons += own;
            if (own > 0)
                _specials++;
            RetireMenu();
            if (_pending != null && _pending.First.Kind == ExecutorType.SpSummon)
                ResetAction();
        }

        public override void OnChaining(int player, ClientCard card)
        {
            base.OnChaining(player, card);
            ObserveAttack();
            RetireMenu();
            if (player != 0 || card == null)
                return;
            if (_pending != null && _pending.First.Kind == ExecutorType.Activate && _link == 0
                && _pending.First.Source == card.Id)
                _link = Duel.CurrentChain.Count + 1;
            if (card.IsCode(CardId.Kairyu))
                _used |= Use.Kairyu;
            if (card.IsCode(CardId.Penguin))
                _used |= Use.Penguin;
            if (card.IsCode(CardId.Kraken) && card.Location == CardLocation.Hand)
                _used |= Use.Kraken;
            if (card.IsCode(CardId.Jellyfish))
                _used |= Duel.CurrentChain.Count == 0 ? Use.Jellyfish : Use.Negate;
        }

        public override void OnDraw(int player)
        {
            base.OnDraw(player);
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link != null && link.IsActivateCode(CardId.OneDayOfPeace))
                _peaceDraws |= 1 << player;
        }

        public override void OnChainSolved(int chainIndex)
        {
            base.OnChainSolved(chainIndex);
            RetireMenu();
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null)
                return;
            bool negated = Duel.IsCurrentSolvingChainNegated();
            // Both players must actually draw before One Day prevents damage.
            if (!negated && link.IsActivateCode(CardId.OneDayOfPeace) && _peaceDraws == 3)
                _noDamageThrough = Duel.Turn + 1;
            if (link.ActivatePlayer != 0)
            {
                if (!negated && link.IsActivateCode(CardId.HallowedLifeBarrier))
                    _noDamageThrough = Math.Max(_noDamageThrough, Duel.Turn);
                if (!negated && link.IsActivateCode(CardId.Waboku, CardId.ThreateningRoar))
                    _battlePrevented = true;
                // Chixiao's search and negate share the same usage limit.
                if (link.IsActivateCode((int)Floodgate.SwordsoulGrandmaster_Chixiao)
                    || (link.IsActivateCode((int)Floodgate.AdamancipatorRisenDragite, (int)Floodgate.BaronnedeFleur)
                        && link.ActivateDescription == Util.GetStringId(link.ActivateId, 1)))
                    _spentNegates.Add(link.ActivateId);
                return;
            }
            if (link.IsActivateCode(CardId.StealthAttack)
                && link.ActivateDescription == Util.GetStringId(CardId.StealthAttack, 1))
                _stealthUsed = true;
            if (link.IsActivateCode(CardId.Whale) && link.ActivateDescription == Util.GetStringId(CardId.Whale, 0))
                _used |= Use.Whale;
            if (SharkAttackEffect(link))
            {
                // Shark limits attacks to the chosen field instance even if the
                // target leaves or only the effect is disabled. A direct attack
                // grant still needs a successful resolution on that instance.
                _sharkAttackRestricted = true;
                if (!negated && !_sharkTargetLost)
                    _sharkAttacker = link.Targets.FirstOrDefault(c => c.Controller == 0
                        && c.Location == CardLocation.MonsterZone && c.IsFaceup());
            }
            if (!negated)
            {
                if (link.IsActivateCode(CardId.Tachyon))
                    _used |= Use.Tachyon | Use.XyzExtra;
                if (link.IsActivateCode(CardId.Sonar))
                    _used |= Use.Sonar;
                if (link.IsActivateCode(CardId.Penguin) || CoralRevival(link))
                    _used |= Use.WaterExtra;
                if (link.IsActivateCode(CardId.Reef))
                    _reefTurns = Duel.Player == 0 ? 3 : 2;
                if (link.IsActivateCode(CardId.Whale) && link.ActivateDescription == Util.GetStringId(CardId.Whale, 0))
                    _directAttack = true;
            }
            if (_pending != null && _link == Duel.SolvingChainIndex && link.IsActivateCode(_pending.First.Source))
            {
                _expected = negated ? null : _pending.Predicted;
                if ((_pending.First.Source == CardId.Jellyfish || _pending.First.Source == CardId.Penguin)
                    && !_pending.CostObserved)
                    Logger.DebugWriteLine("[Kairyu-Shin] Expected payment not observed. Recheck the next menu.");
                if (negated)
                    Logger.DebugWriteLine("[Kairyu-Shin] Effect negated. Replan with observed costs.");
                ResetAction();
            }
        }

        public override void OnChainEnd()
        {
            base.OnChainEnd();
            _peaceDraws = 0;
            _sharkTargetLost = false;
            ResetAction();
        }

        private bool Active(int id)
        {
            return Bot.HasInMonstersZone(id, notDisabled: true, faceUp: true);
        }

        private static bool IsUmi(ClientCard card)
        {
            return card.IsFaceup() && (card.CurrentCode == CardId.Umi ||
                (card.IsCode(CardId.SeaStealthII) && !card.IsDisabled()));
        }

        private bool HasUmi()
        {
            return Bot.GetSpells().Any(IsUmi) || Enemy.GetSpells().Any(IsUmi);
        }

        private bool CanSendUmi()
        {
            // Keep the only live Umi. Sea Stealth II has its printed name in the Deck and hand.
            return Bot.HasInDeck(CardId.Ocean) || Hand(CardId.Ocean) || Bot.GetSpells().Count(IsUmi) > 1;
        }

        private bool NecrovalleyActive()
        {
            return Bot.HasInSpellZone(CardId.Necrovalley, true, true)
                || Enemy.HasInSpellZone(CardId.Necrovalley, true, true);
        }

        private bool CanRestore()
        {
            return Hand(CardId.Ocean) || (!NecrovalleyActive() && (Grave(CardId.Ocean)
                || (Grave(CardId.SeaStealthII) && Bot.GetSpellCountWithoutField() < 5)));
        }

        private bool PenguinDirectFinish()
        {
            // A second Normal Summoned Penguin can close the gap beside Dragon.
            // Keep both in attack rather than flipping one for another search.
            var menu = Duel.MainPhase;
            if (Card.Controller != 0 || !Card.IsCode(CardId.Penguin) || menu == null || !BattleDamageAvailable(menu)
                || Enemy.GetMonsterCount() != 0 || Enemy.LifePoints <= 0 || !Field(CardId.Ocean)
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, CardId.VengefulBogSpirit, CardId.Stumbling,
                    (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB, (int)Floodgate.Lose1Turn }, true, true))
                return false;
            var attackers = DirectAttackers().Where(c => c != Card).ToList();
            if (!attackers.Any(c => c.IsCode(CardId.Kairyu) && WaterAttacker(c))
                || !attackers.Any(c => c.IsCode(CardId.Penguin) && WaterAttacker(c)))
                return false;
            if (Card.Location == CardLocation.Hand && Card.Data != null && menu.SummonableCards.Contains(Card))
            {
                int current = attackers.Sum(c => c.Attack);
                return current < Enemy.LifePoints
                    && current + Card.Data.Attack + FieldAttackBonus(CardAttribute.Water) >= Enemy.LifePoints;
            }
            return WaterAttacker(Card) && DirectPower() >= Enemy.LifePoints;
        }

        private bool SearchWithPenguin()
        {
            return Ready() && !Hand(CardId.Kairyu) && !Active(CardId.Kairyu) && Searchable(CardId.Kairyu)
                && Bot.Hand.Count > 0 && Bot.HasInExtra(CardId.Brionac);
        }

        private bool SearchWithTachyon()
        {
            if (!Ready() || !DefaultCheckWhetherBotCanSearch())
                return false;
            // The top-deck payment is compulsory. Preserve the only other half of a two-card hand.
            if (!Bot.Hand.Any(c => c != Card && KeepValue(c) < 80))
                return false;
            if (!Hand(CardId.Kairyu) && !Active(CardId.Kairyu))
                return Bot.HasInExtra(CardId.DarkArk) && Bot.HasInDeck(CardId.Kairyu);
            return Bot.HasInExtra(CardId.Ark) && ((!Hand(CardId.Jellyfish) && !Active(CardId.Jellyfish) && Bot.HasInDeck(CardId.Jellyfish))
                || (!HasUmi() && Bot.HasInDeck(CardId.Atlantis) && Bot.HasInDeck(CardId.Ocean)));
        }

        // Skill Drain disables a face-up body. Sea Stealth Attack can remove
        // that exact body as cost before the resolving Dragon checks the field.
        private bool CanEvadeDrain(ClientCard dragon)
        {
            return dragon != null && dragon.Controller == 0 && dragon.IsCode(CardId.Kairyu)
                && dragon.Location == CardLocation.MonsterZone && dragon.IsFaceup() && dragon.IsDisabled()
                && dragon.HasAttribute(CardAttribute.Water) && !DefaultCheckWhetherCardIdIsNegated(CardId.Kairyu)
                && (Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true))
                && !_stealthUsed && HasUmi() && Bot.HasInSpellZone(CardId.StealthAttack, true, true)
                && !DefaultCheckWhetherCardIdIsNegated(CardId.StealthAttack)
                && !resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                && !Bot.HasInSpellZone(_CardId.ImperialIronWall, true, true)
                && !Enemy.HasInSpellZone(_CardId.ImperialIronWall, true, true);
        }

        private ClientCard DrainTarget()
        {
            if (Duel.SolvingChainIndex != 0)
                return null;
            var link = Duel.CurrentChainInfo.LastOrDefault(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.Kairyu));
            return link != null && CanEvadeDrain(link.RelatedCard) ? link.RelatedCard : null;
        }

        private bool UseDragon()
        {
            if (Card.IsDisabled())
                return Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                    && Duel.CurrentChain.Count == 0 && (ActivateDescription == 0 || ActivateDescription == -1)
                    && (_used & Use.Kairyu) == 0 && CanEvadeDrain(Card) && DefaultCheckWhetherBotCanSearch()
                    && Support.Any(id => Bot.HasInDeck(id));
            return TryPlan(() => Ready() && DefaultCheckWhetherBotCanSearch());
        }

        private static int Disruption(ClientCard monster)
        {
            if (monster.IsCode((int)Floodgate.BaronnedeFleur, (int)Floodgate.CyberDragonInfinity))
                return 4;
            if (monster.IsCode((int)Floodgate.SwordsoulGrandmaster_Chixiao))
                return 3;
            if (monster.IsCode((int)Floodgate.AdamancipatorRisenDragite, (int)Floodgate.NaturiaBeast,
                (int)Floodgate.NaturiaExterio))
                return 2;
            return monster.IsFloodgate() ? 1 : 0;
        }

        private bool BreakBoard()
        {
            // Imperm loses its hand activation as soon as Ocean is played.
            return Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && Duel.CurrentChain.Count == 0
                && Card.Location == CardLocation.Hand && Bot.GetFieldCount() == 0 && Ready()
                && Enemy.GetFaceupMonsters().Any(c => !c.IsDisabled() && Disruption(c) > 0
                    && !c.IsShouldNotBeTarget() && !c.IsShouldNotBeSpellTrapTarget());
        }

        private bool UseJellyfish()
        {
            if (!Ready())
                return false;
            if (ActivateDescription == Util.GetStringId(CardId.Jellyfish, 1) || (ActivateDescription == -1 && Respond()))
                return Respond() && HasUmi();
            if (Duel.CurrentChain.Count != 0 || !CanSendUmi()
                || DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.Deck))
                return false;
            if (!Active(CardId.Kairyu) && !Hand(CardId.Kairyu) && Searchable(CardId.Kairyu)
                && Duel.MainPhase.ActivableCards.Any(c => c.IsCode(CardId.Sonar, CardId.Tachyon)))
                return false;
            return Hand(CardId.Kairyu) || Hand(CardId.Whale) || Hand(CardId.Raiho) || Hand(CardId.Gagagigo)
                || (Hand(CardId.Atlantis) && HasUmi()) || (Hand(CardId.Jellyfish) && Duel.Turn > 1);
        }

        private bool UseSeaStealthII()
        {
            if (!Ready())
                return false;
            if (Card.Location == CardLocation.Hand || Card.IsFacedown())
                return !Field(CardId.SeaStealthII);
            if (Duel.Phase != DuelPhase.BattleStart)
                return false;
            if (!NecrovalleyActive() && Bot.Graveyard.Any(c => SonarTargets.Contains(c.Id)))
                return true;
            if (!Bot.Hand.Any(c => SonarTargets.Contains(c.Id)))
                return false;
            // This trigger precedes the attack declaration. Spend a hand monster
            // for one turn of defense if the current blockers leave lethal damage.
            return Hand(CardId.Whale) || Field(CardId.StealthAttack)
                || (Duel.Player == 1 && (Hand(CardId.Kraken) || Bot.UnderAttack || LethalAtBattleStart()));
        }

        private ClientCard PendingKraken(out ClientCard rescue)
        {
            // Kraken must reach the hand on resolution to negate the attack.
            rescue = null;
            for (int i = 0; i < Duel.CurrentChainInfo.Count; ++i)
            {
                ChainInfo link = Duel.CurrentChainInfo[i];
                if (link.ActivatePlayer == 0 && link.ActivateLocation == CardLocation.MonsterZone
                    && link.IsActivateCode(CardId.Kraken) && link.ActivateDescription == Util.GetStringId(CardId.Kraken, 1)
                    && !Duel.NegatedChainIndexList.Contains(i + 1) && link.RelatedCard != null
                    && link.RelatedCard.Location == CardLocation.MonsterZone && link.RelatedCard.Controller == 0)
                {
                    for (int j = Duel.CurrentChainInfo.Count - 1; j > i; --j)
                    {
                        ChainInfo reply = Duel.CurrentChainInfo[j];
                        if (reply.ActivatePlayer != 1 || Duel.NegatedChainIndexList.Contains(j + 1))
                            continue;
                        // Banish a different WATER before Break can destroy it.
                        // A negate targeting that ally alone does not warrant this.
                        if (reply.IsActivateCode(CardId.RaigekiBreak))
                        {
                            ClientCard target = Bot.GetFaceupMonsters().FirstOrDefault(c => c != link.RelatedCard
                                && c.HasAttribute(CardAttribute.Water) && reply.Targets.Contains(c));
                            if (target != null)
                            {
                                rescue = target;
                                break;
                            }
                            // Stealth also shields face-up backrow on resolution.
                            // Let a direct threat to a WATER take priority if both are in the chain.
                            if (rescue == null && Bot.GetSpells().Any(c => reply.Targets.Contains(c) && !CycloneTargets(c)
                                && (IsUmi(c) || (c.IsFaceup() && c.IsCode(CardId.StealthAttack)))))
                                rescue = Bot.GetFaceupMonsters().Where(c => c != link.RelatedCard
                                    && c.HasAttribute(CardAttribute.Water))
                                    .OrderByDescending(c => c == _temporaryMonster).ThenByDescending(Spare)
                                    .ThenBy(c => c.IsCode(CardId.Kairyu)).ThenBy(c => c.Attack)
                                    .FirstOrDefault(c => SafeShieldPayment(link.RelatedCard, c));
                        }
                        // A higher link targeting Kraken can stop the return.
                        if (reply.Targets.Contains(link.RelatedCard) && Bot.BattlingMonster != link.RelatedCard
                            && SaveDefender())
                            rescue = Bot.BattlingMonster;
                    }
                    return link.RelatedCard;
                }
            }
            return null;
        }

        private void ResetAttacks()
        {
            _declaredAttacks.Clear();
            _observedAttacker = null;
            _defenderLeftAfterBattle = false;
        }

        private void ObserveAttack()
        {
            // The battle menu only updates Attacked for our monsters. Observe the
            // opponent's public attacker once across chain prompts and target replays.
            if (Duel.Player != 1 || Duel.Phase < DuelPhase.BattleStart || Duel.Phase > DuelPhase.Battle)
                return;
            ClientCard attacker = Enemy.BattlingMonster;
            if (attacker == _observedAttacker && (!_defenderLeftAfterBattle || !Bot.UnderAttack))
                return;
            _defenderLeftAfterBattle = false;
            _observedAttacker = attacker;
            if (attacker == null || attacker.Controller != 1 || attacker.Location != CardLocation.MonsterZone || !attacker.IsFaceup())
                return;
            int spent;
            _declaredAttacks.TryGetValue(attacker, out spent);
            _declaredAttacks[attacker] = spent + 1;
        }

        public override void OnSelectChain(IList<ClientCard> cards)
        {
            base.OnSelectChain(cards);
            ObserveAttack();
        }

        private static bool HasExtraAttack(ClientCard attacker)
        {
            return !attacker.IsDisabled() && attacker.IsCode(CardId.CyberTwinDragon, CardId.Mataza, CardId.Hayabusa);
        }

        private IEnumerable<ClientCard> VisibleAttacks(bool remainingOnly)
        {
            // Kraken negates one attack. A public, unconditional second attack
            // can still hit directly after the last blocker leaves.
            foreach (ClientCard attacker in Enemy.GetFaceupMonsters())
            {
                if (!attacker.IsAttack() || attacker.Attack <= 0)
                    continue;
                int attacks = HasExtraAttack(attacker) ? 2 : 1;
                if (remainingOnly)
                {
                    int spent;
                    _declaredAttacks.TryGetValue(attacker, out spent);
                    if (attacker == Enemy.BattlingMonster || attacker.Attacked)
                        spent = Math.Max(1, spent);
                    attacks -= spent;
                }
                for (int i = 0; i < attacks; ++i)
                    yield return attacker;
            }
        }

        private bool SafeShieldPayment(ClientCard kraken, ClientCard payment)
        {
            var blockers = Bot.GetMonsters().Where(c => c != kraken && c != payment).ToList();
            return Bot.LifePoints <= 0 || BattleDamageEstimate(VisibleAttacks(true), blockers) < Bot.LifePoints;
        }

        private ClientCard PreventLethalTarget(IList<ClientCard> cards)
        {
            if (Duel.Player != 1 || Duel.Phase < DuelPhase.BattleStart || Duel.Phase > DuelPhase.Battle
                || Bot.LifePoints <= 0 || cards.Count < 2)
                return null;
            var attacks = VisibleAttacks(true).ToList();
            // AttackDisabled clears both fields after Kraken's successful negate.
            ClientCard current = Enemy.BattlingMonster;
            if (Bot.UnderAttack && current != null && Enemy.GetFaceupMonsters().Contains(current))
                attacks.Add(current);
            var blockers = Bot.GetMonsters();
            if (BattleDamageEstimate(attacks, blockers) < Bot.LifePoints)
                return null;
            // Recheck each offered attacker once, removing all strikes of this instance.
            return attacks.Distinct().Where(c => cards.Contains(c) && !CanSurviveDestruction(c))
                .OrderByDescending(c => c.Attack)
                .FirstOrDefault(c => BattleDamageEstimate(attacks.Where(other => other != c), blockers) < Bot.LifePoints);
        }

        private static int PiercingMultiplier(ClientCard attacker)
        {
            if (attacker.IsDisabled())
                return 0;
            if (attacker.IsCode(_CardId.BlueEyesChaosMAXDragon))
                return 2;
            return attacker.IsCode(CardId.CyberEndDragon, CardId.SpearDragon, CardId.AncientGearGolem,
                _CardId.UltimateAncientGearGolem, CardId.TwinSwordMarauder) ? 1 : 0;
        }

        private static int DamageOnDestruction(ClientCard attacker, ClientCard blocker, int pierce)
        {
            int margin = attacker.Attack - Math.Max(0, blocker.GetDefensePower());
            if (margin < 0 || (margin == 0 && !blocker.IsAttack()))
                return -1;
            int loss = margin * (blocker.IsAttack() ? 1 : pierce);
            return blocker.IsCode(CardId.OjamaToken) ? loss + 300 : loss;
        }

        private static void RecordBattle(int[] blocked, int[] withDirect, int[] lastStrike, int mask, int next, int loss)
        {
            blocked[next] = Math.Max(blocked[next], blocked[mask] + loss);
            withDirect[next] = Math.Max(withDirect[next], withDirect[mask] + loss);
            if (lastStrike[mask] >= 0)
                lastStrike[next] = Math.Max(lastStrike[next], lastStrike[mask] + loss);
        }

        private static int BattleDamageEstimate(IEnumerable<ClientCard> attackers, IList<ClientCard> blockers)
        {
            // Each mask records which of at most seven blockers can be destroyed.
            // Track damage both with and without reserving unused attacks for direct hits.
            int[] withDirect = Enumerable.Repeat(-1, 1 << blockers.Count).ToArray();
            int[] blocked = new int[withDirect.Length];
            // Only one Marauder can clear the final defender and immediately hit directly.
            int[] lastStrike = Enumerable.Repeat(-1, withDirect.Length).ToArray();
            withDirect[0] = 0;
            foreach (ClientCard attacker in attackers)
            {
                int pierce = PiercingMultiplier(attacker);
                bool marauder = pierce > 0 && attacker.IsCode(CardId.TwinSwordMarauder);
                for (int mask = withDirect.Length - 1; mask >= 0; --mask)
                {
                    if (withDirect[mask] < 0)
                        continue;
                    for (int i = 0; i < blockers.Count; ++i)
                    {
                        int next = mask | (1 << i);
                        if (next == mask)
                            continue;
                        ClientCard blocker = blockers[i];
                        int loss = DamageOnDestruction(attacker, blocker, pierce);
                        if (loss < 0)
                            continue;
                        RecordBattle(blocked, withDirect, lastStrike, mask, next, loss);
                        // A surviving defense target takes no damage and still blocks direct attacks.
                        // Hitting another target after it is already covered by the single-hit choices.
                        if (!marauder || !blocker.IsDefense())
                            continue;
                        lastStrike[next] = Math.Max(lastStrike[next], withDirect[mask] + loss + attacker.Attack);
                        for (int j = 0; j < blockers.Count; ++j)
                        {
                            int second = next | (1 << j);
                            if (second == next)
                                continue;
                            int followUp = DamageOnDestruction(attacker, blockers[j], pierce);
                            if (followUp >= 0)
                                RecordBattle(blocked, withDirect, lastStrike, mask, second, loss + followUp);
                        }
                    }
                    withDirect[mask] += attacker.Attack;
                    if (lastStrike[mask] >= 0)
                        lastStrike[mask] += attacker.Attack;
                }
            }
            int clear = withDirect.Length - 1;
            return Math.Max(blocked.Max(), Math.Max(withDirect[clear], lastStrike[clear]));
        }

        private int PendingNibiru()
        {
            if (Duel.SolvingChainIndex != 0)
                return -1;
            for (int i = Duel.CurrentChainInfo.Count - 1; i >= 0; --i)
            {
                ChainInfo link = Duel.CurrentChainInfo[i];
                if (link.ActivatePlayer == 1 && link.ActivateLocation == CardLocation.Hand
                    && link.IsActivateCode(_CardId.NibiruThePrimalBeing) && !Duel.NegatedChainIndexList.Contains(i + 1))
                    return i;
            }
            return -1;
        }

        private bool NeedsNibiruRescue()
        {
            int index = PendingNibiru();
            if (index < 0)
                return false;
            // Jellyfish can only negate the immediately preceding link.
            if (index + 1 == Duel.CurrentChainInfo.Count)
                return true;
            ChainInfo reply = Duel.CurrentChainInfo[index + 1];
            if (reply.ActivatePlayer != 0 || !reply.IsActivateCode(CardId.Jellyfish)
                || reply.ActivateDescription != Util.GetStringId(CardId.Jellyfish, 1)
                || Duel.NegatedChainIndexList.Contains(index + 2))
                return true;
            // Called by the Grave negates Jellyfish by name even if the field copy leaves.
            for (int i = index + 2; i < Duel.CurrentChainInfo.Count; ++i)
            {
                ChainInfo link = Duel.CurrentChainInfo[i];
                if (link.ActivatePlayer == 1 && link.IsActivateCode(CardId.CalledByTheGrave)
                    && !Duel.NegatedChainIndexList.Contains(i + 1) && link.Targets.Any(c =>
                        c.Controller == 0 && c.Location == CardLocation.Grave && c.IsCode(CardId.Jellyfish)))
                    return true;
            }
            return false;
        }

        private bool HoldStealthForBattle()
        {
            // Stealth's mandatory destruction loses the damage over the blocker.
            // Keep the set trap available for defense if the board changes first.
            if (!Bot.HasInSpellZone(CardId.Ocean, true, true) || !Active(CardId.Kairyu) || Bot.GetMonsterCount() != 2
                || !Enemy.HasInSpellZone(new[] { CardId.VengefulBogSpirit, CardId.Stumbling }, true, true)
                || OpponentAttacking() || DefaultOnBecomeTarget() || ThreatenedBackrow()
                || _directAttack || _sharkAttackRestricted || _battlePrevented || _noDamageThrough != 0
                || AttackLocks().Any() || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor,
                    (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB }, true, true))
                return false;
            var target = LoneNormalAttacker();
            var pair = Bot.GetFaceupMonsters();
            if (target == null || pair.Count != 2 || !pair.Any(c => c.IsCode(CardId.Gagagigo))
                || pair.Any(c => !c.HasAttribute(CardAttribute.Water) || DefaultOnBecomeTarget(c))
                || pair.Max(c => c.Attack) >= Enemy.LifePoints || pair.Sum(c => c.Attack) - target.Attack < Enemy.LifePoints)
                return false;
            if (Duel.Player == 1)
                return true;
            if (Duel.Phase >= DuelPhase.Main2 || pair.Any(c => c.Attacked || _summonedThisTurn.Contains(c)))
                return false;
            if (Duel.Phase == DuelPhase.Main1 && CurrentTiming == -1 && !AI.SelectingEffectYn)
                return Duel.MainPhase.CanBattlePhase && pair.All(c => c.IsAttack() || Duel.MainPhase.ReposableCards.Contains(c));
            return Duel.Phase < DuelPhase.BattleStart || pair.All(c => c.IsAttack());
        }

        private bool UseStealthAttack()
        {
            if (!Ready())
                return false;
            if (Card.IsFacedown() || Card.Location == CardLocation.Hand)
                return (!Field(CardId.StealthAttack) && HasUmi() && !HoldStealthForBattle()) || (!Field(CardId.Ocean) && CanRestore());
            if (ActivateDescription == Util.GetStringId(CardId.StealthAttack, 2))
                return true; // Mandatory start-of-Damage-Step destruction.
            if (!HasUmi())
                return false;
            if (AI.SelectingEffectYn)
                ObserveAttack(); // This prompt skips OnSelectChain.
            ClientCard rescue;
            if (PendingKraken(out rescue) != null)
                return rescue != null;
            if (ActivateDescription == Util.GetStringId(CardId.StealthAttack, 1)
                && (DrainTarget() != null || (NeedsNibiruRescue() && Bot.GetFaceupMonsters().Any(c =>
                    c.HasAttribute(CardAttribute.Water) && !c.HasType(CardType.Token)))))
                return true;
            // The core can advance directly from BattleStart to Main2. Protect the
            // temporary body on a real battle prompt, before its end-of-battle destruction.
            if (SaveRevival() || SaveDefender())
                return true;
            if (!Respond())
                return false;
            var water = Bot.GetFaceupMonsters().Where(c => c.HasAttribute(CardAttribute.Water)).ToList();
            if (water.Any(DefaultOnBecomeTarget))
                return true;
            // Removing any blocker can trigger a replay, even when it was
            // not the current defender. Keep at least one survivable payment.
            return ThreatenedBackrow() && (!OpponentAttacking() || water.Any(c => SafeReplay(Enemy.BattlingMonster, c)));
        }

        private bool ThreatenedBackrow()
        {
            return Bot.GetSpells().Any(c => c.IsFaceup() && DefaultOnBecomeTarget(c) && !CycloneTargets(c));
        }

        private bool OpponentAttacking()
        {
            return Duel.Player == 1 && Bot.UnderAttack && Enemy.BattlingMonster != null;
        }

        private bool CycloneTargets(ClientCard card)
        {
            // Stealth prevents destruction only. A different target in the same chain may still need it.
            return Duel.CurrentChainInfo.Where((link, index) => link.ActivatePlayer == 1
                && link.IsActivateCode(_CardId.CosmicCyclone) && !Duel.NegatedChainIndexList.Contains(index + 1))
                .Any(link => link.Targets.Contains(card));
        }

        private bool SaveRevival()
        {
            if (_temporaryMonster == null || !_temporaryMonster.IsFaceup() ||
                Duel.Phase < DuelPhase.BattleStart || Duel.Phase > DuelPhase.Battle)
                return false;
            if (Duel.Player == 1 && _temporaryMonster.IsCode(CardId.Kraken) && Enemy.GetMonsterCount() != 0)
                return false;
            if (Duel.Player == 0 || Duel.Phase == DuelPhase.Battle || Enemy.GetMonsterCount() == 0)
                return true;
            // Never remove our only blocker or switch off the Dragon lock before an attack.
            return Bot.GetMonsterCount() > 1 && !_temporaryMonster.IsCode(CardId.Kairyu);
        }

        private bool SaveDefender()
        {
            ClientCard defender = Bot.BattlingMonster;
            ClientCard attacker = Enemy.BattlingMonster;
            if (!Bot.UnderAttack || Duel.Player != 1 || defender == null || attacker == null ||
                !defender.IsFaceup() || !defender.HasAttribute(CardAttribute.Water) || StealthBattle(defender))
                return false;
            int power = attacker.GetAttackPower();
            if (Bot.GetMonsterCount() <= 1 && Bot.LifePoints <= power)
                return false;
            if (power < defender.GetDefensePower() || (power == defender.GetDefensePower() && (!defender.IsAttack() || power <= 0)))
                return false;
            // Removing the defender allows the current attack to replay, including
            // against a weaker defense target. Count later attacks only once.
            if (DamageOnDestruction(attacker, defender, PiercingMultiplier(attacker)) >= Bot.LifePoints)
                return true;
            return SafeReplay(attacker, defender);
        }

        private bool SafeReplay(ClientCard attacker, ClientCard payment)
        {
            var blockers = Bot.GetMonsters().Where(c => c != payment).ToList();
            var replay = new[] { attacker }.Concat(VisibleAttacks(true));
            return BattleDamageEstimate(replay, blockers) < Bot.LifePoints;
        }

        private bool UseReef()
        {
            // Wait for the tribute or its negate to resolve before deploying new bodies.
            if (!Ready() || PendingNibiru() >= 0)
                return false;
            if (DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.SpellZone))
                return false;
            // Sea Stealth II has not become Umi while its card activation is pending.
            // Its later Battle Phase effect uses a different description.
            var waters = Bot.GetSpells().Where(c => IsUmi(c) && !Duel.CurrentChainInfo.Any(pending =>
                pending.ActivatePlayer == 0 && pending.RelatedCard == c && pending.IsActivateCode(CardId.SeaStealthII)
                && pending.ActivateDescription == 0)).ToList();
            if (waters.Count == 0)
                return false;
            // Chain to the trap activation, never its temporary banish. Reef resolves
            // first, then Stealth Attack can activate the Umi just sent as cost.
            ChainInfo link = RouteLink();
            if (link != null && link.IsActivateCode(CardId.StealthAttack))
            {
                if (link.ActivateDescription != 0)
                    return false;
                // Necrovalley excludes the paid Umi from Stealth's graveyard choices.
                // Without a second Umi, only pay for an independent reason below.
                if (waters.Count > 1 || Hand(CardId.Ocean) || !NecrovalleyActive())
                    return true;
            }
            if (waters.Any(DefaultOnBecomeTarget))
                return true;
            if (waters.Count >= 2)
                return BattleEmergency() || !Active(CardId.Kairyu) || !Active(CardId.Jellyfish) || Duel.Phase == DuelPhase.End;
            // Spend the last Umi for blockers against plausible lethal damage
            // when no live lock or battle protection needs it.
            if (ReefEmergency() && !Active(CardId.Kairyu) && !Active(CardId.Jellyfish)
                && !Active(CardId.Whale) && !Active(CardId.Kraken) && !Bot.GetFaceupMonsters().Any(StealthBattle))
                return true;
            return Duel.Player == 1 && Duel.Phase == DuelPhase.End &&
                (!Active(CardId.Kairyu) || Hand(CardId.Ocean) || Hand(CardId.SeaStealthII));
        }

        private bool ReefEmergency()
        {
            // The phase can still be BattleStart after damage. Only our
            // attackers have an updated Attacked flag in the battle menu.
            const int battleStart = 0x8, attackDeclaration = 0x1000;
            if (Duel.Player != 1 || CurrentTiming == -1 || Bot.LifePoints <= 0)
                return false;
            if ((CurrentTiming & battleStart) != 0 && Duel.Phase == DuelPhase.BattleStart)
                return LethalAtBattleStart();
            ClientCard attacker = Enemy.BattlingMonster;
            return (CurrentTiming & attackDeclaration) != 0 && Bot.UnderAttack && Bot.BattlingMonster == null
                && Bot.GetMonsterCount() == 0 && attacker != null && attacker.GetAttackPower() >= Bot.LifePoints;
        }

        private bool LethalAtBattleStart()
        {
            var attackers = Enemy.GetFaceupMonsters().Where(c => c.IsAttack() && c.Attack > 0).ToList();
            if (attackers.Any(c => HasExtraAttack(c) || PiercingMultiplier(c) > 0))
                return Bot.LifePoints > 0 && BattleDamageEstimate(VisibleAttacks(false), Bot.GetMonsters()) >= Bot.LifePoints;

            // Upper estimate for ordinary combat. Charge the weakest attacks
            // to blockers, leaving the strongest hits available for direct
            // damage. A defense-position blocker absorbs one whole attack.
            var hits = attackers.Select(c => c.Attack).OrderBy(a => a).ToList();
            var blocks = Bot.GetMonsters().Select(c => c.IsAttack() ? Math.Max(0, c.Attack) : int.MaxValue)
                .OrderBy(a => a).Take(hits.Count).Reverse().ToList();
            int damage = hits.Sum();
            for (int i = 0; i < blocks.Count; ++i)
                damage -= Math.Min(hits[i], blocks[i]);
            return Bot.LifePoints > 0 && damage >= Bot.LifePoints;
        }

        private bool PreserveWhaleAttack()
        {
            // Kraken can be offered immediately after Sonar, before Jellyfish
            // gets an idle menu. Trading Giga here can cost a winning attack.
            if (Duel.Player != 0 || Duel.Phase < DuelPhase.Main1 || Duel.Phase > DuelPhase.Battle
                || Card.Location != CardLocation.Hand || Card.Data == null || !Bot.HasInSpellZone(CardId.Ocean, true, true)
                || Enemy.GetMonsterCount() != 1 || !Enemy.GetFaceupMonsters().Any(c => c.HasType(CardType.Normal))
                || SpiritStopsDirect() || _battlePrevented || _noDamageThrough != 0 || _sharkAttackRestricted
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, (int)Floodgate.GravityBind,
                    (int)Floodgate.LevelLimitAreaB, CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
                return false;
            var team = Bot.GetFaceupMonsters();
            var giga = team.FirstOrDefault(c => c.IsCode(CardId.Gagagigo));
            if (giga == null || team.Any(DefaultOnBecomeTarget) || ThreatenedBackrow())
                return false;
            if (_directAttack)
                return team.Where(WaterAttacker).Sum(c => c.Attack) >= Enemy.LifePoints;
            if ((_used & Use.Whale) != 0 || !BattleDamageAvailable(Duel.MainPhase, chainLength: Duel.CurrentChain.Count)
                || !WaterAttacker(giga) || Duel.CurrentChain.Count > 1 || Respond()
                || Enemy.HasInSpellZone(new[] { _CardId.SkillDrain, (int)Floodgate.SummonLimit,
                    (int)Floodgate.RivalryofWarlords, (int)Floodgate.Lose1Turn }, true, true))
                return false;
            var jelly = team.FirstOrDefault(c => c.IsCode(CardId.Jellyfish) && WaterAttacker(c));
            var whale = team.Concat(Bot.Hand).FirstOrDefault(c => c.IsCode(CardId.Whale));
            if (jelly == null || whale == null || whale.Data == null || DefaultCheckWhetherCardIsNegated(whale))
                return false;
            int bonus = FieldAttackBonus(CardAttribute.Water);
            int power = whale.Attack;
            if (whale.Location == CardLocation.Hand)
            {
                if (team.Count != 2 || DefaultCheckWhetherCardIsNegated(jelly))
                    return false;
                // Once the offered Jellyfish cost has been paid, the last
                // Deck Ocean need not still be available.
                Move pending = PendingMove(CardId.Jellyfish);
                if (pending == null || pending.Target != CardId.Whale || pending.PayFrom != CardLocation.Deck)
                {
                    if ((_used & Use.Jellyfish) != 0 || !Bot.HasInDeck(CardId.Ocean)
                        || DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.Deck))
                        return false;
                }
                power = whale.Data.Attack + bonus;
            }
            else if (team.Count != 3 || !WaterAttacker(whale))
                return false;
            return power + jelly.Attack + Card.Data.Attack + bonus < Enemy.LifePoints
                && power + jelly.Attack + giga.Attack >= Enemy.LifePoints;
        }

        private Move KrakenOceanFinish(Position p, Move planned)
        {
            // Search Ocean instead of next-turn protection only if both WATER
            // bonuses change this battle. Require the actual activation later.
            if (p.Ocean || !p.Sea || Bot.SpellZone[5] != null || p.Spaces < 2 || !p.CanSummonKraken
                || !p.Hand.Contains(CardId.Kraken) || !p.Live(CardId.Kairyu) || !p.Ready(CardId.Ocean)
                || p.Rules.SpellNegate || DefaultSpellMustSetFirst() || Enemy.HasInSpellZone(_CardId.ImperialOrder, true, true)
                || (planned != null && planned.Source != CardId.Kairyu && planned.Source != CardId.Kraken)
                || !HoldKrakenForGiga(needOcean: true))
                return null;
            var offers = p.Rules.Offers;
            if (p.Hand.Contains(CardId.Ocean))
                return offers.FirstOrDefault(m => m.Matches(ExecutorType.Activate, CardId.Ocean, CardLocation.Hand));
            if (!p.Available(Use.Kairyu) || !p.Rules.Search || !p.Deck.Contains(CardId.Ocean)
                || !offers.Any(m => m.Matches(ExecutorType.Activate, CardId.Kairyu, CardLocation.MonsterZone)))
                return null;
            return new Move(CardId.Kairyu, CardLocation.MonsterZone, CardId.Ocean);
        }

        private bool HoldKrakenForGiga(bool needOcean = false)
        {
            // Sea Stealth II revives Giga in Defense Position until the end of
            // battle. Leave Kraken in hand to exchange it for that temporary body.
            var menu = Duel.MainPhase;
            if (menu == null || !CanPlanBattle()
                || Bot.GetMonsterCount() != 1 || Field(CardId.StealthAttack) || NecrovalleyActive()
                || !Bot.HasInSpellZone(CardId.SeaStealthII, true, true) || !Grave(CardId.Gagagigo)
                || Bot.Graveyard.Any(c => !c.IsCode(CardId.Gagagigo) && SonarTargets.Contains(c.Id))
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, (int)Floodgate.GravityBind,
                    (int)Floodgate.LevelLimitAreaB, CardId.VengefulBogSpirit, CardId.Stumbling,
                    (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords }, true, true))
                return false;
            var kraken = menu.SummonableCards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Hand
                && c.IsCode(CardId.Kraken) && c.Data != null && !DefaultCheckWhetherCardIsNegated(c));
            if (kraken == null)
                return false;
            int index = menu.ActivableCards.IndexOf(kraken);
            if (index < 0 || index >= menu.ActivableDescs.Count || menu.ActivableDescs[index] != Util.GetStringId(CardId.Kraken, 0))
                return false;
            var dragon = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Kairyu) && !c.IsDisabled() && WaterAttacker(c));
            var blocker = LoneNormalAttacker();
            if (dragon == null || blocker == null || CanSurviveDestruction(blocker)
                || blocker.IsShouldNotBeTarget() || blocker.IsShouldNotBeMonsterTarget())
                return false;
            int power = kraken.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            int damage = power + dragon.Attack;
            bool oceanDecisive = damage < Enemy.LifePoints && damage + 2 * 200 >= Enemy.LifePoints;
            if (needOcean)
                return oceanDecisive;
            // Without a winning battle the other monster has no clear lane.
            int ordinary = Math.Max(power, dragon.Attack) > blocker.Attack ? damage - blocker.Attack : 0;
            // If Ocean was removed on activation, still clear a blocker that stops
            // both attacks. This recovers Giga and leaves only the lost bonus.
            if (_oceanInterrupted && !Field(CardId.Ocean) && oceanDecisive && ordinary == 0)
                return true;
            return ordinary < Enemy.LifePoints && damage >= Enemy.LifePoints;
        }

        private bool KeepSharkForBattle(ClientCard monster)
        {
            // Imperm stops the grant, not Shark's own attack. Returning Shark
            // to the Extra Deck would also fail Kraken's return-to-hand check.
            if (!monster.IsCode(CardId.NightmareShark) || !SharkAttacker(monster))
                return false;
            if (_sharkAttackRestricted)
                return monster.IsDisabled();
            return Duel.CurrentChainInfo.Any(link => SharkAttackEffect(link) && link.RelatedCard == monster
                && link.Targets.Contains(monster)) && Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 1
                && link.IsActivateCode(CardId.InfiniteImpermanence) && link.Targets.Contains(monster));
        }

        private bool UseKraken()
        {
            if (!Ready())
                return false;
            if (Card.Location == CardLocation.MonsterZone)
                return Duel.Player == 1 && Enemy.BattlingMonster != null;
            return HasUmi() && Enemy.GetMonsterCount() > 0 && !PreserveWhaleAttack() && Bot.GetFaceupMonsters().Any(c =>
                c.HasAttribute(CardAttribute.Water) && !c.IsCode(CardId.Kraken) && !KeepSharkForBattle(c) && (DefaultOnBecomeTarget(c)
                    || c == _temporaryMonster || c.IsCode(CardId.Penguin, CardId.Atlantis, CardId.Gagagigo) || c.IsDisabled()));
        }

        private ClientCard KrakenFinishReturn(IList<ClientCard> offered)
        {
            // Kraken chooses the ally before the destruction target.
            ChainInfo link = RouteLink();
            bool rescue = Duel.CurrentChainInfo.Count == 3;
            if (Duel.SolvingChainIndex != 0 || link == null || link.ActivateLocation != CardLocation.Hand
                || link.ActivateDescription != Util.GetStringId(CardId.Kraken, 0) || link.RelatedCard == null
                || link.RelatedCard.Data == null || Duel.GetCurrentChainCard() != link.RelatedCard
                || !BattleDamageAvailable(Duel.MainPhase, chainLength: rescue ? 3 : 1) || _directAttack || !HasUmi()
                || Bot.GetMonsterCount() != (rescue ? 3 : 2) || Enemy.GetMonsterCount() != 1
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, (int)Floodgate.GravityBind,
                    (int)Floodgate.LevelLimitAreaB, CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
                return null;
            var victim = Enemy.GetFaceupMonsters().FirstOrDefault();
            if (victim == null || !victim.HasType(CardType.Normal) || CanSurviveDestruction(victim)
                || victim.IsShouldNotBeTarget() || victim.IsShouldNotBeMonsterTarget())
                return null;
            var giga = offered.FirstOrDefault(c => c.IsCode(CardId.Gagagigo) && WaterAttacker(c));
            if (giga == null)
                return null;
            int power = link.RelatedCard.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            if (rescue)
            {
                // Imperm disables Whale without removing its attack. A chained
                // Spirit Barrier stops protecting once Kraken clears the blocker.
                var grant = Duel.CurrentChainInfo[0];
                var reply = Duel.CurrentChainInfo[1];
                var jelly = offered.FirstOrDefault(c => c.IsCode(CardId.Jellyfish) && WaterAttacker(c));
                var whale = offered.FirstOrDefault(c => c == grant.RelatedCard && c.IsCode(CardId.Whale) && WaterAttacker(c));
                if (jelly == null || whale == null || (_used & Use.Jellyfish) == 0
                    || !Bot.HasInSpellZone(CardId.Ocean, true, true) || grant.ActivatePlayer != 0
                    || !grant.IsActivateCode(CardId.Whale) || grant.ActivateDescription != Util.GetStringId(CardId.Whale, 0)
                    || reply.ActivatePlayer != 1 || Duel.NegatedChainIndexList.Contains(2)
                    || !(reply.IsActivateCode(CardId.SpiritBarrier)
                        || (reply.IsActivateCode(CardId.InfiniteImpermanence) && reply.Targets.Contains(whale))))
                    return null;
                return power + Math.Max(whale.Attack, giga.Attack) + jelly.Attack < Enemy.LifePoints
                    && power + whale.Attack + giga.Attack >= Enemy.LifePoints ? jelly : null;
            }
            // Trade the lock only if keeping Giga changes the result this turn.
            var dragon = offered.FirstOrDefault(c => c.IsCode(CardId.Kairyu) && !c.IsDisabled() && WaterAttacker(c));
            return dragon != null && power + dragon.Attack < Enemy.LifePoints
                && power + giga.Attack >= Enemy.LifePoints ? dragon : null;
        }

        private bool SpiritStopsDirect()
        {
            // Spirit Barrier can resolve in response to Whale. Recheck it at
            // each attack and allow direct damage again once the field clears.
            return Enemy.GetMonsterCount() != 0 && Enemy.HasInSpellZone(CardId.SpiritBarrier, true, true);
        }

        private bool UseWhale()
        {
            if (!Ready())
                return false;
            if (Card.Location == CardLocation.Grave || ActivateDescription == Util.GetStringId(CardId.Whale, 2))
                return Grave(CardId.Raiho) || Bot.HasInDeck(CardId.Raiho);
            if (Duel.Player == 1)
                return Enemy.GetFaceupMonsters().Count > 0;
            // Codaedalus becomes Umi in a Monster Zone. Resolve the grant
            // before sending it away. Other effects keep their own Umi checks.
            return Duel.Phase == DuelPhase.Main1 && Enemy.GetMonsterCount() != 0 && !SpiritStopsDirect()
                && (HasUmi() || (ActivateDescription == Util.GetStringId(CardId.Whale, 0)
                    && Bot.GetFaceupMonsters().Any(CodaedalusUmi)));
        }

        private bool TributeFree()
        {
            return Card.Level > 0 ? Card.Level <= 4 : Field(CardId.Ocean);
        }

        private bool Spare(ClientCard monster)
        {
            return monster.IsDisabled() || monster.IsCode(CardId.Penguin, CardId.Atlantis, CardId.Gagagigo, CardId.Kraken)
                || (monster.IsCode(CardId.Jellyfish) && !HasUmi());
        }

        private bool SpareTributes()
        {
            int level = Card.Level > 0 ? Card.Level : Card.Data.Level - (Field(CardId.Ocean) ? 1 : 0);
            return Bot.GetMonsters().Count(Spare) >= (level >= 7 ? 2 : 1);
        }

        public override IList<ClientCard> OnSelectTribute(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            Move move = _pending != null && _pending.First.Kind == ExecutorType.Summon ? _pending.First : null;
            return AI.FindTributeSelection(cards.Distinct().OrderByDescending(c => move != null
                && (c.Id == move.Payment || c.Id == move.SecondTribute)).ThenByDescending(Spare)
                .ThenBy(c => c.IsCode(CardId.Kairyu))
                .ThenBy(c => c.Attack).ToList(), min, max);
        }

        private bool ExtraAllowed(ClientCard candidate = null)
        {
            candidate = candidate ?? Card;
            if ((_used & Use.XyzExtra) != 0 && !candidate.HasType(CardType.Xyz))
                return false;
            if ((_used & Use.WaterExtra) != 0 || _reefTurns > 0)
                return candidate.Attribute != 0 ? candidate.HasAttribute(CardAttribute.Water)
                    : candidate.Data != null && candidate.Data.Attribute == (int)CardAttribute.Water;
            return true;
        }

        private IEnumerable<ClientCard> AttackLocks()
        {
            return Enemy.GetSpells().Where(c => c.IsFaceup() && !c.IsDisabled()
                && c.IsCode((int)Floodgate.SwordsofRevealingLight, (int)Floodgate.MessengerofPeace, CardId.NightmaresSteelcage));
        }

        private bool DusterFinish()
        {
            // The shared handler covers multiple backrow cards. Spend Duster
            // on a single attack lock before trading away a winning pair.
            if (Card.Controller != 0 || !Ready() || DefaultCheckWhetherSpellActivateWillBeNegated(Card)
                || !BattleDamageAvailable(Duel.MainPhase, true) || Enemy.GetMonsterCount() != 0
                || Enemy.GetSpellCount() != 1 || Enemy.LifePoints <= 0)
                return false;
            var blocker = Enemy.GetSpells()[0];
            if (!blocker.IsFaceup() || blocker.IsDisabled())
                return false;
            var attacks = DirectAttackers().Select(c => c.Attack).ToList();
            if (attacks.Sum() < Enemy.LifePoints)
                return false;
            if (blocker.IsCode((int)Floodgate.GravityBind, CardId.TheDarkDoor))
                return DirectPower() < Enemy.LifePoints;
            if (blocker.IsCode((int)Floodgate.MessengerofPeace))
                return attacks.Where(power => power < 1500).Sum() < Enemy.LifePoints;
            return AttackLocks().Any();
        }

        private bool BattleDamageAvailable(MainPhase menu, bool returningLocks = false, int chainLength = 0)
        {
            // Mega's direct attacks still require permission to attack and deal damage,
            // whether the planner finds Mega through Penguin, Sonar or the opening hand.
            return Duel.Player == 0 && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1 && menu.CanBattlePhase
                && Duel.CurrentChain.Count == chainLength && _noDamageThrough == 0 && !_battlePrevented
                && !_sharkAttackRestricted && !DefaultCheckWhetherNumber41IsActive()
                && (returningLocks || !AttackLocks().Any());
        }

        private bool CanPlanBattle()
        {
            return BattleDamageAvailable(Duel.MainPhase) && !_directAttack
                && Enemy.GetMonsterCount() > 0 && Enemy.LifePoints > 0;
        }

        private bool OrdinaryLethal(IList<ClientCard> defenders, bool reposition = false)
        {
            // Preserve a winning battle line before spending extra materials.
            // Compare ordinary attacks only if every blocker is face-up.
            var attackers = Bot.GetFaceupMonsters().Where(c => !c.Attacked && c.Attack > 0
                && (c.IsAttack() || (reposition && Duel.MainPhase.ReposableCards.Contains(c)))).ToList();
            bool single = defenders.Count == 1 && Enemy.GetMonsterCount() == 1 && defenders[0].HasType(CardType.Normal);
            // These attack restrictions apply with or without the Kairyu-Shin lock.
            bool barrier = single && Enemy.HasInSpellZone(CardId.SpiritBarrier, true, true);
            bool oneAttack = Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true);
            if (single && Enemy.HasInSpellZone((int)Floodgate.GravityBind, true, true))
                attackers.RemoveAll(c => c.Level >= 4);
            if (single && Enemy.HasInSpellZone(CardId.VengefulBogSpirit, true, true))
                attackers.RemoveAll(_summonedThisTurn.Contains);
            if (!barrier && attackers.Where(c => c.CanDirectAttack).Sum(c => c.Attack) >= Enemy.LifePoints)
                return true;
            if (single)
            {
                // Stealth destroys the lone blocker before damage calculation.
                // The opening attacker spends its attack even against a weaker monster.
                var lead = barrier ? SpiritBarrierLead(attackers, defenders) : null;
                if (lead == null)
                    lead = StealthAttacker(attackers.Where(c => !c.CanDirectAttack));
                if (lead == null && (barrier || oneAttack))
                {
                    // Otherwise GameAI leads with the strongest attacker.
                    // Spirit Barrier stops its damage until the monster is gone.
                    lead = attackers.OrderByDescending(c => c.Attack).FirstOrDefault();
                    if (lead == null || lead.Attack <= defenders[0].GetDefensePower())
                        return false;
                    if (!barrier)
                        return DamageOnDestruction(lead, defenders[0], PiercingMultiplier(lead)) >= Enemy.LifePoints;
                }
                if (lead != null)
                    return !oneAttack && attackers.Where(c => c != lead).Sum(c => c.Attack) >= Enemy.LifePoints;
            }
            return defenders.Count == Enemy.GetMonsterCount() && !defenders.Any(c => c.IsMonsterInvincible() || c.IsMonsterDangerous())
                && BattleDamageEstimate(attackers, defenders) >= Enemy.LifePoints;
        }

        private bool KeepRankFourAttackers(bool beforeTribute = false)
        {
            if (Enemy.GetMonsterCount() != 1 || !CanPlanBattle())
                return false;
            var defenders = Enemy.GetFaceupMonsters();
            // The summon handler runs before both Stealth reposition handlers.
            // Count only position changes offered for the winning pair now.
            bool reposition = beforeTribute && Enemy.HasInSpellZone(CardId.Stumbling, true, true)
                && !Enemy.HasInSpellZone((int)Floodgate.LevelLimitAreaB, true, true)
                && Bot.GetMonsterCount() == 2 && Active(CardId.Kairyu) && Field(CardId.Gagagigo)
                && (Bot.GetFaceupMonsters().All(StealthBattle)
                    || (Bot.HasInSpellZone(CardId.StealthAttack) && !Field(CardId.StealthAttack) && HoldStealthForBattle()));
            return defenders.Count == 1 && defenders[0].HasType(CardType.Normal) && OrdinaryLethal(defenders, reposition);
        }

        private bool NeedDirectAttack()
        {
            if (Card.Controller != 0 || !CanPlanBattle() || !Ready()
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true))
                return false;
            var defenders = Enemy.GetFaceupMonsters();
            if (defenders.Any(c => !c.IsDisabled() && (c.IsCode((int)Floodgate.MajestysFiend)
                || (Disruption(c) >= 3 && !_spentNegates.Contains(c.Id)))))
                return false;
            return !OrdinaryLethal(defenders);
        }

        private static bool WaterAttacker(ClientCard card)
        {
            return card.Controller == 0 && card.Location == CardLocation.MonsterZone && card.IsFaceup()
                && card.HasAttribute(CardAttribute.Water) && card.IsAttack() && !card.Attacked && card.Attack > 0;
        }

        private static int AttributeBonus(ClientCard field, CardAttribute attribute)
        {
            if (field == null || !field.IsFaceup() || field.IsDisabled())
                return 0;
            switch (field.Id)
            {
                case CardId.Ocean: return (attribute & CardAttribute.Water) != 0 ? 200 : 0;
                case CardId.GaiaPower: return (attribute & CardAttribute.Earth) != 0 ? 500 : 0;
                case CardId.Umiiruka: return (attribute & CardAttribute.Water) != 0 ? 500 : 0;
                case CardId.MoltenDestruction: return (attribute & CardAttribute.Fire) != 0 ? 500 : 0;
                case CardId.RisingAirCurrent: return (attribute & CardAttribute.Wind) != 0 ? 500 : 0;
                case CardId.LuminousSpark: return (attribute & CardAttribute.Light) != 0 ? 500 : 0;
                case CardId.MysticPlasmaZone: return (attribute & CardAttribute.Dark) != 0 ? 500 : 0;
                default: return 0;
            }
        }

        private int FieldAttackBonus(CardAttribute attribute)
        {
            return AttributeBonus(Bot.SpellZone[5], attribute) + AttributeBonus(Enemy.SpellZone[5], attribute);
        }

        private IEnumerable<List<ClientCard>> RankThreePairs(IList<ClientCard> faceup)
        {
            // A live Jellyfish is the last choice, and only for a decisive hit.
            var spare = faceup.Where(c => !c.IsCode(CardId.Kairyu) && (Spare(c) || c.IsCode(CardId.Jellyfish))).ToList();
            return Util.GetXyzMaterials(spare, 3, 2)
                .OrderBy(p => p.Count(c => !Spare(c))).ThenBy(p => p.Sum(c => c.Attack));
        }

        private bool SharkAttacker(ClientCard card)
        {
            // Giving a WATER a direct attack does not lift an attack lock.
            // Stumbling has already changed the positions of existing bodies.
            return WaterAttacker(card) && (!_summonedThisTurn.Contains(card)
                || !Enemy.HasInSpellZone(CardId.VengefulBogSpirit, true, true))
                && (card.Level < 4 || !Enemy.HasInSpellZone((int)Floodgate.GravityBind, true, true));
        }

        private Move JellyfishForShark(Position p)
        {
            // The Main Deck planner would keep a duplicate Jellyfish in hand.
            // Normal Summon it without spending another Ocean when an older
            // attacker can finish. Recheck the actual Xyz offer afterward.
            Conditions r = p.Rules;
            if (!r.Battle || _directAttack || r.Drain || !p.Ocean || !p.Available(Use.Normal) || !p.CanSpecial
                || r.EnemyCount != 1 || r.EnemyLife <= 0 || p.Bodies.Count != 2 || !p.Live(CardId.Jellyfish)
                || !p.Hand.Contains(CardId.Jellyfish) || p.Level(CardId.Jellyfish) != 3
                || !Enemy.HasInSpellZone(CardId.VengefulBogSpirit, true, true)
                || Enemy.HasInSpellZone(new[] { (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords,
                    (int)Floodgate.Lose1Turn }, true, true))
                return null;
            var shark = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(CardId.NightmareShark));
            var team = Bot.GetFaceupMonsters();
            var blockers = Enemy.GetFaceupMonsters();
            if (shark == null || !ExtraAllowed(shark) || DefaultCheckWhetherCardIsNegated(shark)
                || blockers.Count != 1 || !blockers[0].HasType(CardType.Normal) || OrdinaryLethal(blockers)
                || !team.Any(c => c.IsCode(CardId.Jellyfish) && c.Level == 3 && !c.IsMonsterNotBeXyzMaterial())
                || !team.Any(c => !c.IsCode(CardId.Jellyfish) && SharkAttacker(c) && c.Attack >= r.EnemyLife))
                return null;
            return r.Offers.FirstOrDefault(m => m.Matches(ExecutorType.Summon, CardId.Jellyfish, CardLocation.Hand));
        }

        private bool SummonNightmareShark()
        {
            if (Card.Location != CardLocation.Extra || Card.Data == null || !ExtraAllowed() || !NeedDirectAttack())
                return false;
            int power = Card.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            var faceup = Bot.GetFaceupMonsters();
            if (SpiritStopsDirect())
            {
                // With no direct damage, keep the pair unless only Shark
                // can defeat the last blocker and survive the battle.
                var blocker = Enemy.GetFaceupMonsters().FirstOrDefault();
                if (Enemy.GetMonsterCount() != 1 || blocker == null || !blocker.HasType(CardType.Normal)
                    || blocker.IsMonsterInvincible() || blocker.IsMonsterDangerous() || power <= blocker.GetDefensePower()
                    || faceup.Any(c => WaterAttacker(c) && c.Attack > blocker.GetDefensePower()))
                    return false;
            }
            var pair = RankThreePairs(faceup).FirstOrDefault(p => power >= Enemy.LifePoints
                || faceup.Any(c => !p.Contains(c) && WaterAttacker(c) && c.Attack >= Enemy.LifePoints));
            if (pair == null)
                return false;
            AI.SelectMaterials(pair);
            return true;
        }

        private bool RepositionSharkBeforePenguin()
        {
            // Stumbling leaves the surviving Shark in Defense. Turn it first
            // only when the grant is already offered. Recheck the next menu.
            var menu = Duel.MainPhase;
            if (menu == null || Bot.GetMonsterCount() != 1 || !Card.IsFaceup() || !Card.IsDefense()
                || Card.Attacked || !Card.HasAttribute(CardAttribute.Water) || Card.OverlayCount < 1
                || Card.Attack < Enemy.LifePoints || !Enemy.HasInSpellZone(CardId.Stumbling, true, true)
                || !menu.SummonableCards.Any(c => c.Controller == 0 && c.IsCode(CardId.Penguin))
                || SpiritStopsDirect() || !NeedDirectAttack() || OrdinaryLethal(Enemy.GetFaceupMonsters(), true))
                return false;
            return menu.ActivableCards.Where((c, i) => c == Card && i < menu.ActivableDescs.Count
                && menu.ActivableDescs[i] == Util.GetStringId(CardId.NightmareShark, 1)).Any();
        }

        private bool UseNightmareShark()
        {
            // Offset zero would consume an extra Level 3 on summon.
            return ActivateDescription == Util.GetStringId(CardId.NightmareShark, 1)
                && Card.Location == CardLocation.MonsterZone && Card.IsFaceup() && Card.OverlayCount > 0
                && !SpiritStopsDirect() && NeedDirectAttack()
                && Bot.GetFaceupMonsters().Any(c => SharkAttacker(c) && c.Attack >= Enemy.LifePoints);
        }

        private bool SharkAttackEffect(ChainInfo link)
        {
            return link != null && link.ActivatePlayer == 0 && link.ActivateLocation == CardLocation.MonsterZone
                && link.IsActivateCode(CardId.NightmareShark)
                && link.ActivateDescription == Util.GetStringId(CardId.NightmareShark, 1);
        }

        private IList<ClientCard> SelectNightmareShark(IList<ClientCard> own, int hint)
        {
            ChainInfo link = RouteLink();
            if (!SharkAttackEffect(link) || Duel.GetCurrentChainCard() != link.RelatedCard)
                return null;
            ClientCard choice = null;
            if (hint == HintMsg.RemoveXyz)
                choice = own.Where(c => c.Location == CardLocation.Overlay && c.OwnTargets.Contains(link.RelatedCard))
                    .OrderByDescending(c => SonarTargets.Contains(c.Id)).FirstOrDefault();
            if (hint == HintMsg.Faceup)
                choice = own.Where(SharkAttacker).OrderByDescending(c => c.Attack)
                    .ThenByDescending(c => c == link.RelatedCard).FirstOrDefault();
            return choice != null ? new[] { choice } : null;
        }

        private ClientCard GrampulseTarget()
        {
            var locks = AttackLocks().ToList();
            return locks.Count == 1 && !locks[0].IsShouldNotBeTarget() && !locks[0].IsShouldNotBeMonsterTarget()
                ? locks[0] : null;
        }

        private ClientCard LancerDiscard()
        {
            return Bot.Hand.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Hand
                && c.HasType(CardType.Spell | CardType.Trap));
        }

        private bool LancerAfterRemoval(int burn = 0, ClientCard blocker = null)
        {
            // Check the actual Lancer offer again after removal resolves.
            var lancer = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(CardId.Lancer));
            if (lancer == null || lancer.Data == null || !ExtraAllowed(lancer) || LancerDiscard() == null
                || (blocker == null ? lancer.Data.Attack + FieldAttackBonus(CardAttribute.Water) + burn < Enemy.LifePoints
                    : !LancerBattleFinish(lancer, blocker, blocker.Attack))
                || Enemy.HasInSpellZone(new[] { (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords,
                    CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
                return false;
            if (Card.Location == CardLocation.Extra)
                return Bot.GetMonsterCount() == 2;
            // On a later turn, let a face-down ally flip before deciding
            // whether Dragon still needs the transfer after the last detach.
            if (Card.OverlayCount == 1)
            {
                if (!Active(CardId.Kairyu) || (blocker == null && Bot.GetMonsters().Any(c => c.IsFacedown())))
                    return false;
            }
            else if (Bot.GetMonsterCount() != 1)
                return false;
            return Card.Rank == 3 && !Card.IsMonsterNotBeXyzMaterial()
                && Duel.MainPhase.SpecialSummonableCards.Contains(lancer);
        }

        private ClientCard LoneNormalAttacker(bool allowSpirit = false)
        {
            if (Enemy.GetMonsterCount() != 1 || (!allowSpirit && SpiritStopsDirect()))
                return null;
            var target = Enemy.GetFaceupMonsters().FirstOrDefault();
            return target != null && target.IsAttack() && target.HasType(CardType.Normal) && target.Attack >= 0
                && !target.IsMonsterInvincible() && !target.IsMonsterDangerous() ? target : null;
        }

        private bool GrampulseFinish(int power, bool considerLancer = false)
        {
            if (Card.Controller != 0 || !Ready() || !BattleDamageAvailable(Duel.MainPhase, true) || Enemy.LifePoints <= 0
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true)
                || Enemy.HasInSpellZone(new[] { CardId.VengefulBogSpirit, CardId.Stumbling }, true, true)
                || GrampulseTarget() == null)
                return false;
            if (Enemy.GetMonsterCount() == 0)
                return power >= Enemy.LifePoints || (considerLancer && LancerAfterRemoval()) || FortressAfterRemoval();
            // With the final detach Grampulse loses its attack. Only count
            // Lancer's own attacks through a single visible blocker.
            if (Card.Location == CardLocation.MonsterZone && Card.OverlayCount == 1)
            {
                var blocker = LoneNormalAttacker(allowSpirit: true);
                return blocker != null && considerLancer && !Bot.HasInSpellZone(CardId.StealthAttack, true, true)
                    && LancerAfterRemoval(blocker: blocker);
            }
            // Keep Grampulse's last material when it wins the battle. Otherwise
            // compare Fortress's single attack and Lancer's paid follow-up.
            if (Card.Location == CardLocation.Extra ? Bot.GetMonsterCount() != 2 : Bot.GetMonsterCount() != 1 || Card.OverlayCount < 2)
                return false;
            var target = LoneNormalAttacker(allowSpirit: true);
            if (target == null)
                return false;
            if (!SpiritStopsDirect() && (power - target.Attack >= Enemy.LifePoints || FortressAfterRemoval(blocker: target)))
                return true;
            return considerLancer && LancerAfterRemoval(blocker: target);
        }

        private bool FortressFinish(ClientCard fortress, int burn = 0, ClientCard blocker = null)
        {
            // Fortress transfers a Rank 3 or 4 without Lancer's Spell/Trap discard.
            int needed = Enemy.LifePoints + (blocker == null ? 0 : blocker.Attack) - burn;
            return fortress != null && fortress.Controller == 0 && fortress.Location == CardLocation.Extra
                && fortress.Data != null && ExtraAllowed(fortress) && LancerDiscard() == null
                && Enemy.LifePoints > 0
                && fortress.Data.Attack + FieldAttackBonus(CardAttribute.Water) >= needed
                && !Enemy.HasInSpellZone(new[] { (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords,
                    CardId.VengefulBogSpirit, CardId.Stumbling }, true, true);
        }

        private bool FortressAfterRemoval(int burn = 0, ClientCard blocker = null)
        {
            var fortress = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(CardId.Fortress));
            if (!FortressFinish(fortress, burn, blocker))
                return false;
            // Kragen must clear the sole monster before a direct transfer can win.
            if (Card.IsCode(CardId.StealthKragen))
            {
                if (Card.Location != CardLocation.Extra || Enemy.GetMonsterCount() != 1 || Bot.GetMonsterCount() != 2)
                    return false;
                // Spend the Dragon/Giga lock only after Dragon has used its search.
                if (Bot.HasInSpellZone(CardId.Ocean, true, true))
                    return (_used & Use.Kairyu) != 0 && Active(CardId.Kairyu) && Field(CardId.Gagagigo);
                // Without Ocean, Jellyfish can bring out its own Level 4 partner.
                return (_used & Use.Jellyfish) != 0 && Bot.GetFaceupMonsters().Count(c => c.IsCode(CardId.Jellyfish)) == 2;
            }
            if (Card.Location == CardLocation.Extra)
                return Bot.GetMonsterCount() == 2;
            // Even the last detach is safe if a transfer is still offered.
            return Bot.GetMonsterCount() == 1 && Card.Rank == 3 && !Card.IsMonsterNotBeXyzMaterial()
                && Duel.MainPhase.SpecialSummonableCards.Contains(fortress);
        }

        private bool FortressWithSpawns(ClientCard target)
        {
            // After Kragen floats, a third attacker can make the transfer
            // decisive. Leave the other Spawn and Jellyfish free to attack.
            if (target == null || !CanPlanBattle() || Enemy.LifePoints <= 0
                || Card.Location != CardLocation.Extra || Card.Data == null || !ExtraAllowed()
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, CardId.VengefulBogSpirit, CardId.Stumbling,
                    (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB }, true, true))
                return false;
            var attackers = Bot.GetFaceupMonsters().Where(c => WaterAttacker(c)
                && c.IsCode(CardId.KragenSpawn, CardId.Jellyfish)).ToList();
            var spawns = attackers.Where(c => c.IsCode(CardId.KragenSpawn) && c.HasType(CardType.Xyz)
                && c.Rank == 4 && c.OverlayCount > 0 && !Duel.MainPhase.ActivableCards.Contains(c)).ToList();
            if (spawns.Count != 2 || !attackers.Any(c => c.IsCode(CardId.Jellyfish))
                || OrdinaryLethal(Enemy.GetFaceupMonsters()))
                return false;
            var material = spawns.Where(c => !c.IsMonsterNotBeXyzMaterial()
                && Util.GetBotAvailZonesFromExtraDeck(c, CardType.Xyz) != 0).OrderBy(c => c.Attack).FirstOrDefault();
            int power = Card.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            if (material == null || power <= target.Attack
                || power - target.Attack + attackers.Where(c => c != material).Sum(c => c.Attack) < Enemy.LifePoints)
                return false;
            AI.SelectMaterials(material, HintMsg.XyzMaterial);
            return true;
        }

        private bool SummonFortress()
        {
            // Recheck the surviving monster, actual damage and Ocean bonus.
            // A stopped Kragen must not transfer past the surviving monster.
            var target = LoneNormalAttacker();
            if (Bot.GetMonsterCount() >= 3)
                return FortressWithSpawns(target);
            if (target == null && (Enemy.GetMonsterCount() != 0 || DirectPower() >= Enemy.LifePoints))
                return false;
            if (Bot.GetMonsterCount() != 1 || !FortressFinish(Card, blocker: target) || !BattleDamageAvailable(Duel.MainPhase))
                return false;
            var material = Bot.GetFaceupMonsters().FirstOrDefault(c => c.HasType(CardType.Xyz)
                && !c.IsMonsterNotBeXyzMaterial() && ((c.IsCode(CardId.Grampulse) && c.Rank == 3)
                    || (c.IsCode(CardId.StealthKragen) && c.Rank == 4)));
            if (material == null || Util.GetBotAvailZonesFromExtraDeck(material, CardType.Xyz) == 0
                || (target != null && (!material.IsCode(CardId.Grampulse) || !CanTransferForBattle(material, target))))
                return false;
            AI.SelectMaterials(material, HintMsg.XyzMaterial);
            return true;
        }

        private bool SummonGrampulse()
        {
            if (Card.Location != CardLocation.Extra || Card.Data == null || !ExtraAllowed()
                || !GrampulseFinish(Card.Data.Attack + FieldAttackBonus(CardAttribute.Water), true))
                return false;
            var pair = RankThreePairs(Bot.GetFaceupMonsters()).FirstOrDefault();
            if (pair == null)
                return false;
            AI.SelectMaterials(pair);
            return true;
        }

        private bool UseGrampulse()
        {
            if (ActivateDescription != Util.GetStringId(CardId.Grampulse, 0)
                || Card.Location != CardLocation.MonsterZone || !Card.IsFaceup() || Card.OverlayCount < 1)
                return false;
            if (Card.OverlayCount >= 2)
                return WaterAttacker(Card) && GrampulseFinish(Card.Attack, true);
            // A final detach stops Grampulse from attacking. Check the allies
            // first, then consider a legal transfer onto the empty Xyz monster.
            return GrampulseFinish(DirectPower(Card), true);
        }

        private IEnumerable<ClientCard> DirectAttackers()
        {
            return Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked && c.Attack > 0
                && (!c.IsCode(CardId.Grampulse) || c.OverlayCount > 0 || c.IsDisabled()));
        }

        private int DirectPower(ClientCard excluded = null)
        {
            bool levelLock = Enemy.HasInSpellZone(new[] { (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB }, true, true);
            var attacks = DirectAttackers().Where(c => c != excluded && (!levelLock || c.Level < 4))
                .Select(c => c.Attack).DefaultIfEmpty(0);
            return Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true) ? attacks.Max() : attacks.Sum();
        }

        private IList<ClientCard> SelectGrampulse(IList<ClientCard> cards, int hint)
        {
            ChainInfo link = RouteLink();
            if (Duel.SolvingChainIndex != 0 || link == null || link.ActivateLocation != CardLocation.MonsterZone
                || link.ActivateDescription != Util.GetStringId(CardId.Grampulse, 0)
                || Duel.GetCurrentChainCard() != link.RelatedCard)
                return null;
            ClientCard choice = null;
            if (hint == HintMsg.RemoveXyz)
                choice = cards.Where(c => c != null && c.Controller == 0 && c.Location == CardLocation.Overlay
                    && c.OwnTargets.Contains(link.RelatedCard)).OrderByDescending(c => c.IsCode(CardId.Jellyfish)).FirstOrDefault();
            if (hint == HintMsg.Destroy)
                choice = GrampulseTarget();
            return choice != null && cards.Contains(choice) ? new[] { choice } : null;
        }

        private bool CanTransferForBattle(ClientCard material, ClientCard target)
        {
            if (target == null || target.Data == null)
                return false;
            // After Kragen's destruction both Spawn can attack, but neither
            // converts the blocker to WATER. Keep them if they already win.
            if (material.IsCode(CardId.KragenSpawn))
                return Bot.GetMonsterCount() == 2 && Bot.GetFaceupMonsters().Count(c => c.IsCode(CardId.KragenSpawn)
                    && c.Rank == 4 && c.OverlayCount > 0 && WaterAttacker(c) && !c.IsDisabled()
                    && !Duel.MainPhase.ActivableCards.Contains(c)) == 2 && !OrdinaryLethal(Enemy.GetFaceupMonsters());
            // The empty Xyz monster itself pays for Lancer's second attack.
            if (material.IsCode(CardId.Grampulse) && material.OverlayCount == 0 && !material.IsDisabled())
                return Active(CardId.Kairyu) && !Bot.HasInSpellZone(CardId.StealthAttack, true, true)
                    && (SpiritStopsDirect() || DirectPower(material) - target.Attack < Enemy.LifePoints);
            // Keep a winning attacker or a pending removal.
            if (Bot.GetMonsterCount() != 1 || !WaterAttacker(material) || Duel.MainPhase.ActivableCards.Contains(material)
                || (!SpiritStopsDirect() && material.Attack - target.Attack >= Enemy.LifePoints))
                return false;
            // Impermanence switches off Kragen's WATER conversion but leaves
            // the Xyz monster available for Lancer's alternate summon.
            if (material.IsCode(CardId.StealthKragen))
                return material.IsDisabled() || target.HasAttribute(CardAttribute.Water);
            return material.IsCode(CardId.Grampulse) && !material.IsDisabled() && material.OverlayCount == 1;
        }

        private bool LancerFinish(ClientCard material)
        {
            int power = Card.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            if (Enemy.GetMonsterCount() == 0)
                return DirectPower() < Enemy.LifePoints && power >= Enemy.LifePoints;
            var target = LoneNormalAttacker(allowSpirit: true);
            if (!CanTransferForBattle(material, target))
                return false;
            // Only Kragen changes the victim's attribute. Restore its original
            // bonus before applying Lancer's 500 ATK loss.
            int attack = target.Attack;
            if (material.IsCode(CardId.StealthKragen) && !material.IsDisabled())
                attack += FieldAttackBonus((CardAttribute)target.Data.Attribute) - FieldAttackBonus(CardAttribute.Water);
            return LancerBattleFinish(Card, target, attack);
        }

        private bool LancerBattleFinish(ClientCard lancer, ClientCard target, int attack)
        {
            if (target.Data == null || DefaultCheckWhetherCardIsNegated(lancer)
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true)
                || Enemy.HasInSpellZone(new[] { _CardId.SkillDrain, (int)Floodgate.Lose1Turn }, true, true))
                return false;
            int power = lancer.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            int advantage = power - Math.Max(0, attack - 500);
            if (advantage <= 0)
                return false;
            // Spirit Barrier stops the first hit's damage. Destroying the
            // last monster leaves Lancer's follow-up direct attack unshielded.
            int damage = SpiritStopsDirect() ? 0 : advantage;
            return damage >= Enemy.LifePoints || (!target.IsMonsterHasPreventActivationEffectInBattle()
                && damage + power >= Enemy.LifePoints);
        }

        private bool SummonLancer()
        {
            // Recheck the field after removal. Losing Ocean can leave Grampulse
            // short of a direct finish even when it cleared the attack lock.
            if (Card.Location != CardLocation.Extra || Card.Controller != 0 || Card.Data == null || !ExtraAllowed()
                || !BattleDamageAvailable(Duel.MainPhase) || Enemy.LifePoints <= 0
                || Enemy.HasInSpellZone(new[] { CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
                return false;
            var faceup = Bot.GetFaceupMonsters();
            var material = faceup.FirstOrDefault(c => (c.IsCode(CardId.StealthKragen)
                || (c.IsCode(CardId.Grampulse) && c.Rank == 3)) && c.HasType(CardType.Xyz)
                && c.Rank > 0 && c.Rank <= 4 && !c.IsMonsterNotBeXyzMaterial());
            if (material == null && Enemy.GetMonsterCount() == 1)
                material = faceup.FirstOrDefault(c => c.IsCode(CardId.KragenSpawn) && c.HasType(CardType.Xyz)
                    && !c.IsMonsterNotBeXyzMaterial());
            if (material == null || Util.GetBotAvailZonesFromExtraDeck(material, CardType.Xyz) == 0
                || !LancerFinish(material) || Util.GetXyzMaterials(faceup, 4, 3).Any())
                return false;
            var discard = LancerDiscard();
            if (discard == null)
                return false;
            // The alternate procedure selects the Xyz monster before asking for the discard.
            AI.SelectMaterials(material, HintMsg.XyzMaterial);
            AI.SelectCard(discard);
            return true;
        }

        private bool UseLancer()
        {
            // The Battle Start negate has a different description. Only pay
            // for the follow-up actually offered after clearing the field.
            return Card.Controller == 0 && Card.Location == CardLocation.MonsterZone && Card.IsFaceup() && Card.IsAttack()
                && Card.OverlayCount > 0 && Ready() && Duel.Player == 0 && Enemy.GetMonsterCount() == 0
                && Duel.Phase >= DuelPhase.BattleStart && Duel.Phase <= DuelPhase.Battle
                && (ActivateDescription == Util.GetStringId(CardId.Lancer, 3) || (AI.SelectingEffectYn && ActivateDescription == -1))
                && _noDamageThrough == 0 && !_battlePrevented && !AttackLocks().Any();
        }

        private bool CodaedalusUmi(ClientCard card)
        {
            // Only use this fallback on actual grant, self-send or cost offers.
            // A client without a refreshed Alias still knows the enabled Link.
            return card != null && card.Controller == 0 && card.Location == CardLocation.MonsterZone
                && card.IsCode(CardId.Codaedalus) && card.IsFaceup() && !DefaultCheckWhetherCardIsNegated(card)
                && (card.CurrentCode == CardId.Umi || card.CurrentCode == CardId.Codaedalus);
        }

        private static bool ActiveBog(ClientCard card)
        {
            return card.IsFaceup() && !card.IsDisabled() && card.IsCode(CardId.VengefulBogSpirit);
        }

        private bool CodaedalusFinish()
        {
            if (!BattleDamageAvailable(Duel.MainPhase) || SpiritStopsDirect() || Enemy.LifePoints <= 0
                || Enemy.GetMonsterCount() != 1 || !Enemy.GetFaceupMonsters().Any(c => c.HasType(CardType.Normal))
                || Enemy.GetSpells().Count(ActiveBog) > 2 || !Enemy.GetSpells().Any(ActiveBog)
                || Enemy.HasInSpellZone(new[] { CardId.Stumbling, (int)Floodgate.GravityBind,
                    (int)Floodgate.LevelLimitAreaB, (int)Floodgate.Lose1Turn, _CardId.SkillDrain }, true, true)
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true)
                || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone))
                return false;
            return Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Whale) && WaterAttacker(c)
                && _summonedThisTurn.Contains(c) && !DefaultCheckWhetherCardIsNegated(c) && c.Attack >= Enemy.LifePoints);
        }

        private bool CodaedalusClearsSwords(ClientCard link)
        {
            // Keep Dragon and the Link. Sending Ocean removes both WATER
            // bonuses, so recheck the damage before paying for Swords.
            var ocean = Bot.SpellZone[5];
            if (link == null || link.Controller != 0 || !link.IsCode(CardId.Codaedalus) || link.Data == null
                || ocean == null || !ocean.IsCode(CardId.Ocean) || !ocean.IsFaceup() || ocean.IsDisabled()
                || Duel.MainPhase == null || !BattleDamageAvailable(Duel.MainPhase, true) || _directAttack
                || Enemy.GetMonsterCount() != 0 || Enemy.LifePoints <= 0 || AttackLocks().Count() != 1
                || !Enemy.HasInSpellZone((int)Floodgate.SwordsofRevealingLight, true, true)
                || DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.SpellZone)
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, CardId.VengefulBogSpirit, CardId.Stumbling,
                    (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB, (int)Floodgate.Lose1Turn,
                    (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords, _CardId.SkillDrain }, true, true)
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true))
                return false;
            var dragon = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Kairyu) && WaterAttacker(c));
            if (dragon == null)
                return false;
            if (link.Location == CardLocation.Extra)
                return ExtraAllowed(link) && !DefaultCheckWhetherCardIsNegated(link)
                    && Duel.MainPhase.SpecialSummonableCards.Contains(link)
                    && dragon.Attack - 200 + link.Data.Attack + AttributeBonus(Enemy.SpellZone[5], CardAttribute.Water)
                        >= Enemy.LifePoints;
            return WaterAttacker(link) && dragon.Attack + link.Attack - 400 >= Enemy.LifePoints;
        }

        private bool PenguinForCodaedalus()
        {
            var menu = Duel.MainPhase;
            return menu != null && Card.Controller == 0 && Card.Location == CardLocation.Hand
                && menu.SummonableCards.Contains(Card) && Bot.GetMonsterCount() == 2
                && Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Penguin) && c.HasAttribute(CardAttribute.Water))
                && menu.SpecialSummonableCards.Any(CodaedalusClearsSwords);
        }

        private bool SummonCodaedalus()
        {
            if (Card.Controller != 0 || Card.Location != CardLocation.Extra || !ExtraAllowed() || !Ready()
                || Bot.GetMonsterCount() != 3 || _directAttack)
                return false;
            // Keep Dragon by using both Penguins against Swords. With no
            // Umi, instead convert the spent searcher and Jellyfish for Mega.
            bool swords = CodaedalusClearsSwords(Card);
            if (!swords && (HasUmi() || (_used & Use.Whale) != 0 || (_used & Use.Jellyfish) == 0 || !CodaedalusFinish()))
                return false;
            var pair = Util.GetLinkMaterials(Bot.GetFaceupMonsters(), 2, 2, 2, c => c.HasAttribute(CardAttribute.Water)
                && (swords ? c.IsCode(CardId.Penguin)
                    : _summonedThisTurn.Contains(c) && c.IsCode(CardId.Penguin, CardId.Jellyfish))).FirstOrDefault();
            if (pair == null || !pair.Any(c => c.IsCode(CardId.Penguin))
                || (!swords && !pair.Any(c => c.IsCode(CardId.Jellyfish))))
                return false;
            AI.SelectMaterials(pair, HintMsg.LinkMaterial);
            return true;
        }

        private bool UseCodaedalus()
        {
            return CodaedalusUmi(Card) && ActivateDescription == Util.GetStringId(CardId.Codaedalus, 2)
                && (_directAttack ? CodaedalusFinish() : CodaedalusClearsSwords(Card));
        }

        private IList<ClientCard> SelectCodaedalus(IList<ClientCard> cards, int min, int max)
        {
            ChainInfo link = RouteLink();
            if (link == null || link.ActivateLocation != CardLocation.MonsterZone
                || link.ActivateDescription != Util.GetStringId(CardId.Codaedalus, 2) || min != 1)
                return null;
            if (Duel.SolvingChainIndex == 0)
            {
                var cost = link.RelatedCard;
                if (!_directAttack && cost == Duel.GetCurrentChainCard() && CodaedalusUmi(cost))
                {
                    var ocean = Bot.SpellZone[5];
                    return ocean != null && cards.Contains(ocean) && ocean.IsCode(CardId.Ocean) && ocean.IsFaceup()
                        && !ocean.IsDisabled() ? new[] { ocean } : null;
                }
                return cost != null && cost == Duel.GetCurrentChainCard() && cards.Contains(cost)
                    && CodaedalusUmi(cost) ? new[] { cost } : null;
            }
            // The grant survives the cost. Recheck new restrictions revealed
            // in the chain. One direct attack still fits through The Dark Door.
            var enemy = cards.Where(c => c != null && c.Controller == 1 && c.Location == CardLocation.SpellZone)
                .Distinct().ToList();
            var locks = enemy.Where(c => c.IsFaceup() && !c.IsDisabled() && c.IsCode(CardId.VengefulBogSpirit,
                CardId.SpiritBarrier, (int)Floodgate.GravityBind, (int)Floodgate.SwordsofRevealingLight,
                (int)Floodgate.MessengerofPeace, CardId.NightmaresSteelcage)).ToList();
            int limit = Math.Min(2, max);
            if (!_directAttack && locks.Count <= limit && locks.Any(c => c.IsCode((int)Floodgate.SwordsofRevealingLight)))
                return locks;
            if (locks.Count > 0 && locks.Count <= limit && _directAttack && !_battlePrevented && _noDamageThrough == 0
                && Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Whale) && WaterAttacker(c) && c.Attack >= Enemy.LifePoints))
                return locks;
            return enemy.Count == 0 ? null : enemy.OrderByDescending(locks.Contains)
                .ThenByDescending(c => c.IsFaceup() && !c.IsDisabled()).Take(limit).ToList();
        }

        private List<ClientCard> CoralMaterials(ClientCard anemone)
        {
            // With just two spare WATER monsters, either Extra Monster Zone
            // leaves the downward arrow open for a returning attacker.
            if (anemone == null || anemone.Controller != 0 || anemone.Location != CardLocation.Extra
                || anemone.Data == null || !ExtraAllowed(anemone) || DefaultCheckWhetherCardIsNegated(anemone)
                || Bot.GetMonsterCount() != 2 || Enemy.GetMonsterCount() > 1 || !BattleDamageAvailable(Duel.MainPhase)
                || _directAttack || NecrovalleyActive()
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true)
                || Enemy.HasInSpellZone(new[] { _CardId.SkillDrain, CardId.TheDarkDoor, CardId.Stumbling,
                    CardId.VengefulBogSpirit, (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB,
                    (int)Floodgate.SummonLimit, (int)Floodgate.RivalryofWarlords, (int)Floodgate.Lose1Turn }, true, true))
                return null;
            int bonus = FieldAttackBonus(CardAttribute.Water);
            int power = anemone.Data.Attack + bonus;
            if (Enemy.GetMonsterCount() == 0)
            {
                if (DirectPower() >= Enemy.LifePoints)
                    return null;
            }
            else
            {
                // Anemone attacks the lone normal monster first. Keep both
                // original attackers if they already have enough damage.
                var defenders = Enemy.GetFaceupMonsters();
                if (defenders.Count != 1 || !defenders[0].IsAttack() || !defenders[0].HasType(CardType.Normal)
                    || defenders[0].Attack < 0 || defenders[0].Attack >= power || defenders[0].IsMonsterInvincible()
                    || defenders[0].IsMonsterDangerous() || SpiritStopsDirect() || OrdinaryLethal(defenders))
                    return null;
                power -= defenders[0].Attack;
            }
            var pair = Util.GetLinkMaterials(Bot.GetFaceupMonsters(), 2, 2, 2, c => c.Owner == 0
                && c.HasAttribute(CardAttribute.Water) && !c.IsCode(CardId.Kairyu) && Spare(c)).FirstOrDefault();
            if (pair == null || (Util.GetBotAvailZonesFromExtraDeck(pair, CardType.Link) & Zones.ExtraMonsterZones) == 0)
                return null;
            // Revive a spent material. Its printed ATK applies in the Graveyard.
            var target = pair.FirstOrDefault(c => c.IsCode(CardId.Jellyfish, CardId.Kraken)
                && c.Data != null && c.Data.Attack <= 1500 && !DefaultCheckWhetherBotWillBeBanished(c));
            return target != null && power + target.Data.Attack + bonus >= Enemy.LifePoints ? pair : null;
        }

        private bool BattleFinishOffered()
        {
            var offers = Duel.MainPhase.SpecialSummonableCards;
            return CoralMaterials(offers.FirstOrDefault(c => c.IsCode(CardId.CoralAnemone))) != null
                || SpiderMaterials(offers.FirstOrDefault(c => c.IsCode(CardId.SpiderShark))) != null;
        }

        private bool SummonCoralAnemone()
        {
            var pair = CoralMaterials(Card);
            if (pair == null)
                return false;
            AI.SelectMaterials(pair, HintMsg.LinkMaterial);
            return true;
        }

        private bool CoralRevival(ChainInfo link)
        {
            return link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.CoralAnemone)
                && link.ActivateLocation == CardLocation.MonsterZone
                && link.ActivateDescription == Util.GetStringId(CardId.CoralAnemone, 0);
        }

        private bool UseCoralAnemone()
        {
            return Card.Controller == 0 && Card.Location == CardLocation.MonsterZone && Card.IsFaceup() && Ready()
                && ActivateDescription == Util.GetStringId(CardId.CoralAnemone, 0) && !NecrovalleyActive()
                && Bot.Graveyard.Any(c => c.IsCode(CardId.Jellyfish, CardId.Kraken));
        }

        private List<ClientCard> SpiderMaterials(ClientCard shark)
        {
            if (shark == null || shark.Controller != 0 || shark.Location != CardLocation.Extra || shark.Data == null
                || !ExtraAllowed(shark) || DefaultCheckWhetherCardIsNegated(shark)
                || !BattleDamageAvailable(Duel.MainPhase) || _directAttack || Enemy.LifePoints <= 0
                || Bot.GetMonsterCount() != 2 || KeepRankFourAttackers()
                || (Active(CardId.Kairyu) && HasUmi()) || Bot.HasInSpellZone(_CardId.SkillDrain, true, true)
                || Enemy.HasInSpellZone(new[] { _CardId.SkillDrain, CardId.VengefulBogSpirit, CardId.Stumbling,
                    (int)Floodgate.Lose1Turn }, true, true))
                return null;
            int power = shark.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            if (Enemy.GetMonsterCount() == 0)
            {
                // A single Rank 4 can attack through the level restrictions
                // or replace two attacks when The Dark Door permits only one.
                if (power < Enemy.LifePoints || DirectPower() >= Enemy.LifePoints
                    || !Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, (int)Floodgate.GravityBind,
                        (int)Floodgate.LevelLimitAreaB }, true, true))
                    return null;
            }
            else
            {
                // Declare a safe attack even if the trigger is stopped. The reduction
                // applies to the defender and cannot take its ATK below zero.
                var target = LoneNormalAttacker();
                if (target == null || target.IsMonsterHasPreventActivationEffectInBattle() || power <= target.Attack
                    || power - Math.Max(0, target.Attack - 1000) < Enemy.LifePoints)
                    return null;
            }
            var spare = Bot.GetFaceupMonsters().Where(c => c.HasAttribute(CardAttribute.Water)
                && !c.IsCode(CardId.Kairyu) && Spare(c)).ToList();
            return Util.GetXyzMaterials(spare, 4, 2).FirstOrDefault();
        }

        private bool SummonSpiderShark()
        {
            var pair = SpiderMaterials(Card);
            if (pair == null)
                return false;
            AI.SelectMaterials(pair, HintMsg.XyzMaterial);
            return true;
        }

        private bool UseSpiderShark()
        {
            if (Card.Controller != 0 || !Ready())
                return false;
            bool confirm = AI.SelectingEffectYn && ActivateDescription == -1;
            if (Card.Location == CardLocation.Grave)
                return (confirm || ActivateDescription == Util.GetStringId(CardId.SpiderShark, 1)) && !NecrovalleyActive()
                    && Bot.GetGraveyardMonsters().Any(c => c != Card && c.IsCanRevive());
            var enemy = Enemy.BattlingMonster;
            return Card.Location == CardLocation.MonsterZone && Card.IsFaceup() && Card.OverlayCount > 0
                && (confirm || ActivateDescription == Util.GetStringId(CardId.SpiderShark, 0))
                && enemy != null && enemy.IsFaceup() && enemy.IsAttack() && enemy.Attack > 0
                && (Duel.Player == 1 || (Bot.BattlingMonster == Card && !SpiritStopsDirect()
                    && Card.Attack - enemy.Attack < Enemy.LifePoints));
        }

        private IList<ClientCard> SelectBattleDetach(IList<ClientCard> own, int source)
        {
            ChainInfo link = RouteLink();
            if (Duel.SolvingChainIndex != 0 || link == null || link.ActivateLocation != CardLocation.MonsterZone
                || link.ActivateDescription != Util.GetStringId(source, source == CardId.Lancer ? 3 : 0)
                || Duel.GetCurrentChainCard() != link.RelatedCard)
                return null;
            var cost = own.Where(c => c.Location == CardLocation.Overlay && c.OwnTargets.Contains(link.RelatedCard))
                .OrderByDescending(c => c.IsCode(CardId.Jellyfish)).FirstOrDefault();
            return cost != null ? new[] { cost } : null;
        }

        private IList<ClientCard> SelectSpiderRevival(IList<ClientCard> own)
        {
            ChainInfo link = RouteLink();
            if (Duel.SolvingChainIndex != 0 || link == null || Duel.GetCurrentChainCard() != link.RelatedCard)
                return null;
            if (link.ActivateLocation != CardLocation.Grave || link.ActivateDescription != Util.GetStringId(CardId.SpiderShark, 1))
                return null;
            var choice = own.Where(c => c.Location == CardLocation.Grave && c != link.RelatedCard && c.IsMonster())
                .OrderByDescending(c => c.Attack).FirstOrDefault();
            return choice != null ? new[] { choice } : null;
        }

        private List<ClientCard> NumberMaterials(bool dark)
        {
            if (!Enemy.GetFaceupMonsters().Any(c => c.IsSpecialSummoned && (dark || c.IsAttack())
                && !c.IsShouldNotBeTarget() && !c.IsShouldNotBeMonsterTarget()))
                return null;
            // After Ocean leaves, surplus copies of Kairyu-Shin can return to Level 5.
            // Always retain a live copy for the lock and for the next search.
            var faceup = Bot.GetFaceupMonsters();
            var keeper = faceup.FirstOrDefault(c => c.IsCode(CardId.Kairyu) && !c.IsDisabled());
            var spare = faceup.Where(c => c != keeper && (Spare(c) || c.IsCode(CardId.Kairyu))).ToList();
            return Util.GetXyzMaterials(spare, dark ? 5 : 4, dark ? 3 : 2).FirstOrDefault();
        }

        private bool SummonNumber()
        {
            if (!ExtraAllowed() || (Card.IsCode(CardId.Ark) && KeepRankFourAttackers()))
                return false;
            var materials = NumberMaterials(Card.IsCode(CardId.DarkArk));
            if (materials == null || (Card.IsCode(CardId.Ark) && Card.Data != null
                && Card.Data.Attack + FieldAttackBonus(CardAttribute.Water) < Enemy.LifePoints && BattleFinishOffered()))
                return false;
            AI.SelectMaterials(materials);
            return true;
        }

        private bool KragenBeforeArk()
        {
            var ark = Duel.MainPhase.SpecialSummonableCards.FirstOrDefault(c => c.IsCode(CardId.Ark));
            if (ark == null || ark.Data == null || !KragenFinish())
                return false;
            var materials = NumberMaterials(false);
            if (materials == null)
                return false;
            // Keep ARK's absorption when it already clears the way for lethal.
            if (Enemy.GetMonsterCount() == 1 && CanPlanBattle()
                && !Enemy.HasInSpellZone(new[] { CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
            {
                int remaining = Bot.GetFaceupMonsters().Where(c => !materials.Contains(c) && WaterAttacker(c)).Sum(c => c.Attack);
                if (ark.Data.Attack + FieldAttackBonus(CardAttribute.Water) + remaining >= Enemy.LifePoints)
                    return false;
            }
            return SummonKragen();
        }

        private bool KragenFinish()
        {
            if (Card.Data == null || Card.Controller != 0 || Duel.Player != 0 || Duel.CurrentChain.Count != 0
                || (Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2)
                || _noDamageThrough != 0 || _directAttack || _sharkAttacker != null || Enemy.LifePoints <= 0)
                return false;
            var victims = Enemy.GetFaceupMonsters();
            if (victims.Count == 0 || victims.Count != Enemy.GetMonsterCount()
                || victims.Any(c => c.Attribute == 0 || !c.HasType(CardType.Normal) || CanSurviveDestruction(c)))
                return false;
            // Replace only the attribute bonuses lost or gained on becoming WATER.
            // Other changes to observed ATK, including debuffs, still contribute.
            int bonus = FieldAttackBonus(CardAttribute.Water);
            int burn = victims.Max(c => Math.Max(0, c.Attack - FieldAttackBonus((CardAttribute)c.Attribute) + bonus)) / 2;
            // Kragen destroys just one monster. Its effect damage can finish
            // through an attack lock or after the Battle Phase has ended.
            return burn >= Enemy.LifePoints || (victims.Count == 1 && NeedDirectAttack()
                && !Enemy.HasInSpellZone(new[] { CardId.VengefulBogSpirit, CardId.Stumbling }, true, true)
                && (Card.Data.Attack + bonus + burn >= Enemy.LifePoints
                    || LancerAfterRemoval(burn) || FortressAfterRemoval(burn)));
        }

        private bool SummonKragen()
        {
            if (Card.Location != CardLocation.Extra || !ExtraAllowed() || !Ready()
                || DefaultCheckWhetherNumber41IsActive() || KeepRankFourAttackers()
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true)
                || !Enemy.GetFaceupMonsters().Any(c => !CanSurviveDestruction(c)))
                return false;
            // Kragen neutralizes the lock even if the Dragon stays on the field.
            bool locked = Active(CardId.Kairyu) && HasUmi();
            bool finish = KragenFinish();
            if (!finish && (locked || BattleFinishOffered()))
                return false;
            // Sea Stealth II keeps Jellyfish live at Level 4. Spend its negate
            // only for a finish, after exhausting ordinary spare materials.
            var spare = Bot.GetFaceupMonsters().Where(c => c.HasAttribute(CardAttribute.Water)
                && (c.IsCode(CardId.Kairyu) ? locked : Spare(c) || (finish && c.IsCode(CardId.Jellyfish))))
                .OrderBy(c => c.IsCode(CardId.Kairyu) && !c.IsDisabled())
                .ThenBy(c => !Spare(c)).ThenBy(c => c.Attack).ToList();
            var pair = Util.GetXyzMaterials(spare, 4, 2).FirstOrDefault();
            if (pair == null)
                return false;
            AI.SelectMaterials(pair);
            return true;
        }

        private bool KragenRecovery(ChainInfo link)
        {
            return link != null && link.ActivatePlayer == 0 && !Duel.IsCurrentSolvingChainNegated()
                && link.IsActivateCode(CardId.StealthKragen, CardId.KragenSpawn)
                && link.HasLocation(CardLocation.Grave | CardLocation.Removed)
                && link.ActivateDescription == Util.GetStringId(link.ActivateId, 1);
        }

        private bool UseKragen()
        {
            if (Card.Controller != 0)
                return false;
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link != null)
            {
                // SelectEffectYesNo names the newly summoned monster, but the
                // attachment description belongs to the destroyed monster.
                return AI.SelectingEffectYn && KragenRecovery(link)
                    && ActivateDescription == Util.GetStringId(link.ActivateId, 2)
                    && Card.Location == CardLocation.MonsterZone && Card != link.RelatedCard
                    && (link.IsActivateCode(CardId.KragenSpawn) || Card.IsCode(CardId.KragenSpawn));
            }
            if (!Ready())
                return false;
            // The core can send a generic trigger confirmation. Only the
            // destroyed monster's recovery can activate from these locations.
            if ((ActivateDescription == Util.GetStringId(Card.Id, 1) || (AI.SelectingEffectYn && ActivateDescription == -1))
                && (Card.Location == CardLocation.Grave || Card.Location == CardLocation.Removed))
                return Card.IsCode(CardId.StealthKragen) ? Bot.HasInExtra(CardId.KragenSpawn)
                    : !NecrovalleyActive() && !(Active(CardId.Kairyu) && HasUmi())
                        && Bot.Graveyard.Any(c => c != Card && c.IsCode(CardId.StealthKragen, CardId.KragenSpawn));
            return Card.Location == CardLocation.MonsterZone && Card.IsFaceup()
                && ActivateDescription == Util.GetStringId(Card.Id, 0)
                && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && Enemy.GetFaceupMonsters().Any(c => c.HasAttribute(CardAttribute.Water) && !CanSurviveDestruction(c))
                && !Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0
                    && c.IsActivateCode(CardId.StealthKragen, CardId.KragenSpawn)
                    && c.ActivateDescription == Util.GetStringId(c.ActivateId, 0));
        }

        private IList<ClientCard> SelectKragen(IList<ClientCard> cards, int min, int max, int hint)
        {
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || Duel.IsCurrentSolvingChainNegated())
                return null;
            bool kragen = link.IsActivateCode(CardId.StealthKragen);
            if (hint == HintMsg.Destroy && min <= 1 && link.ActivateLocation == CardLocation.MonsterZone
                && link.ActivateDescription == Util.GetStringId(link.ActivateId, 0))
            {
                // A non-targeting choice at resolution. Recheck the offered
                // monsters and current ATK after any intervening chain links.
                var victim = cards.Where(c => c != null && c.Controller == 1 && c.Location == CardLocation.MonsterZone
                    && c.IsFaceup() && c.HasAttribute(CardAttribute.Water)).OrderBy(CanSurviveDestruction)
                    .ThenByDescending(c => kragen && _noDamageThrough == 0 && Enemy.LifePoints > 0 && c.Attack / 2 >= Enemy.LifePoints)
                    .ThenByDescending(c => c.IsDisabled() ? 0 : Disruption(c)).ThenByDescending(c => c.Attack)
                    .FirstOrDefault();
                return victim != null ? new[] { victim } : null;
            }
            if (!KragenRecovery(link))
                return null;
            var own = cards.Where(c => c != null && c.Controller == 0).Distinct();
            if (hint == HintMsg.SpSummon)
            {
                var summons = own.Where(c => kragen
                    ? c.Location == CardLocation.Extra && c.IsCode(CardId.KragenSpawn)
                    : c.Location == CardLocation.Grave && c != link.RelatedCard && c.IsCode(CardId.StealthKragen, CardId.KragenSpawn))
                    .OrderByDescending(c => c.IsCode(CardId.StealthKragen)).Take(max).ToList();
                return summons.Count >= Math.Max(1, min) ? summons : null;
            }
            if (hint == HintMsg.XyzMaterial && min <= 1)
            {
                // Keep Kragen available for Spawn's revival and leave Sea
                // Stealth II's revival targets in the graveyard when possible.
                var material = own.Where(c => c.Location == CardLocation.Grave && c.HasAttribute(CardAttribute.Water))
                    .OrderBy(c => c.IsCode(CardId.StealthKragen)).ThenBy(c => SonarTargets.Contains(c.Id))
                    .ThenBy(c => c.Attack).FirstOrDefault();
                return material != null ? new[] { material } : null;
            }
            return null;
        }

        private bool WhiteAuraVictim(ClientCard monster)
        {
            return monster.IsAttack() && !CanSurviveDestruction(monster);
        }

        private bool WhiteAuraFinish(IList<ClientCard> pair)
        {
            if (HasUmi() || Card.Data == null || !NeedDirectAttack()
                || Enemy.HasInSpellZone(new[] { (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB,
                    CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
                return false;
            var blockers = Enemy.GetFaceupMonsters();
            if (blockers.Count != Enemy.GetMonsterCount() || blockers.Any(c => !c.HasType(CardType.Normal)))
                return false;
            // The summon clears Attack Position monsters. White Aura can pierce
            // twice against monsters, but cannot follow either hit with a direct attack.
            int power = Card.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            var defenders = blockers.Where(c => c.IsDefense()).ToList();
            if (defenders.Count > 2 || defenders.Any(c => c.Defense < 0 || c.Defense >= power))
                return false;
            int damage = power;
            if (defenders.Count != 0)
                damage = Enemy.HasInSpellZone(CardId.SpiritBarrier, true, true) ? 0 : defenders.Sum(c => power - c.Defense);
            if (!Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true))
                damage += Bot.GetFaceupMonsters().Where(c => !pair.Contains(c) && WaterAttacker(c)).Sum(c => c.Attack);
            return damage >= Enemy.LifePoints || (defenders.Count == 1 && WhiteAuraDoubleAttack(pair));
        }

        private bool SummonWhiteAuraWhale()
        {
            if (Card.Location != CardLocation.Extra || !ExtraAllowed() || !Ready() || _directAttack
                || (Active(CardId.Kairyu) && HasUmi()) || DefaultCheckWhetherNumber41IsActive()
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true))
                return false;
            // Without Umi, Mega Fortress Whale can pair with a Penguin that
            // kept its Tuner type after an interrupted search.
            var spare = Bot.GetFaceupMonsters().Where(c => c.HasAttribute(CardAttribute.Water)
                && !c.IsCode(CardId.Kairyu) && (c.IsCode(CardId.Whale) ? !HasUmi() : Spare(c))).ToList();
            var pair = Util.GetSynchroMaterials(spare, 8, 1, 1, false, false).FirstOrDefault();
            if (pair == null)
                return false;
            var victims = Enemy.GetFaceupMonsters().Where(WhiteAuraVictim).ToList();
            if (victims.Count < 2 && !victims.Any(c => c.Attack >= pair.Max(m => m.Attack) || Disruption(c) > 0)
                && !WhiteAuraFinish(pair))
                return false;
            AI.SelectMaterials(pair);
            return true;
        }

        private static bool WhiteAuraCost(ClientCard card, ClientCard source)
        {
            return card != source && card.Controller == 0 && card.Location == CardLocation.Grave && card.IsMonster()
                && (card.Attribute != 0 ? card.HasAttribute(CardAttribute.Water)
                    : card.Data != null && card.Data.Attribute == (int)CardAttribute.Water);
        }

        private bool WhiteAuraDoubleAttack(IList<ClientCard> pair = null)
        {
            // White Aura attacks twice only against monsters. Compare both
            // hits with the direct or piercing damage left after the wipe.
            if ((pair == null && !WaterAttacker(Card)) || !BattleDamageAvailable(Duel.MainPhase) || _directAttack || HasUmi()
                || Enemy.GetMonsterCount() != 2 || SpiritStopsDirect()
                || Enemy.HasInSpellZone(new[] { (int)Floodgate.GravityBind, (int)Floodgate.LevelLimitAreaB,
                    CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
                return false;
            int power = pair == null ? Card.Attack : Card.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            var blockers = Enemy.GetFaceupMonsters();
            if (blockers.Count != 2 || !blockers.Any(c => c.IsAttack())
                || blockers.Any(c => !c.HasType(CardType.Normal) || c.GetDefensePower() < 0
                    || c.GetDefensePower() >= power || c.IsMonsterDangerous() || c.IsMonsterInvincible()))
                return false;
            // GameAI leads with the strongest attacker while defenders remain.
            var allies = DirectAttackers().Where(c => c != Card && (pair == null || !pair.Contains(c))).ToList();
            if (allies.Any(c => !WaterAttacker(c) || c.Attack >= power))
                return false;
            int follow = Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true) ? 0 : allies.Sum(c => c.Attack);
            int afterWipe = power - blockers.Where(c => c.IsDefense()).Sum(c => c.Defense) + follow;
            return afterWipe < Enemy.LifePoints
                && blockers.Sum(c => power - c.GetDefensePower()) + follow >= Enemy.LifePoints;
        }

        private bool UseWhiteAuraWhale()
        {
            if (Card.Controller != 0 || !Ready() || Duel.SolvingChainIndex != 0)
                return false;
            bool confirm = AI.SelectingEffectYn && ActivateDescription == -1;
            if (Card.Location == CardLocation.Grave)
                return (confirm || ActivateDescription == Util.GetStringId(Card.Id, 1))
                    && !NecrovalleyActive() && Bot.Graveyard.Any(c => WhiteAuraCost(c, Card));
            return Card.Location == CardLocation.MonsterZone && Card.IsFaceup()
                && (confirm || ActivateDescription == Util.GetStringId(Card.Id, 0))
                && Enemy.GetFaceupMonsters().Any(WhiteAuraVictim) && !WhiteAuraDoubleAttack();
        }

        protected override IEnumerable<ClientCard> GetBrionacCosts()
        {
            // Brionac must discard to the GY. A replacement can affect only some card types.
            return base.GetBrionacCosts().Where(c => c.Data != null
                && !DefaultCheckWhetherBotWillBeBanished((CardType)c.Data.Type, CardLocation.Hand));
        }

        protected override IEnumerable<ClientCard> GetBrionacTargets(ClientCard brionac)
        {
            // DefaultExecutor owns both the repeated discard prompts and the exact
            // return count. The paid cards have already left the hand at targeting.
            if (brionac == _removalFinisher && Duel.GetCurrentChainCard() == brionac)
                return _removalTargets;
            return base.GetBrionacTargets(brionac);
        }

        private IList<ClientCard> SynchroFinish(IList<ClientCard> pair)
        {
            if (!BattleDamageAvailable(Duel.MainPhase, true) || Enemy.LifePoints <= 0 || _directAttack
                || Enemy.HasInSpellZone(new[] { (int)Floodgate.LevelLimitAreaB, CardId.Stumbling }, true, true))
                return null;
            var blockers = Enemy.GetFaceupMonsters();
            if (blockers.Count != Enemy.GetMonsterCount() || blockers.Any(c => !c.HasType(CardType.Normal)))
                return null;
            var locks = AttackLocks().ToList();
            // Returning Gravity Bind or Bog Spirit lifts its attack restriction.
            // It cannot undo a position change from Stumbling or Level Limit.
            bool gravity = Enemy.HasInSpellZone((int)Floodgate.GravityBind, true, true);
            bool bog = Enemy.HasInSpellZone(CardId.VengefulBogSpirit, true, true);
            if (gravity || bog)
            {
                // Use this line only when every attack needs the lock removed.
                // Keep mixed boards with an unaffected attacker or a live Umi lock.
                if ((Active(CardId.Kairyu) && HasUmi()) || Bot.GetFaceupMonsters().Where(WaterAttacker)
                    .Any(c => (gravity && c.Level < 4) || (bog && !_summonedThisTurn.Contains(c))))
                    return null;
                locks.AddRange(Enemy.GetSpells().Where(c => c.IsFaceup() && !c.IsDisabled()
                    && c.IsCode((int)Floodgate.GravityBind, CardId.VengefulBogSpirit)));
            }
            bool oneAttack = Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true);
            if (locks.Count == 0 && (oneAttack && blockers.Count == 0
                ? DirectPower() >= Enemy.LifePoints : OrdinaryLethal(blockers)))
                return null;
            int synchroPower = pair == null ? Card.Attack : Card.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            int power = pair == null ? 0 : synchroPower;
            int strongest = power;
            foreach (var attacker in Bot.GetFaceupMonsters().Where(WaterAttacker))
            {
                if (pair != null && pair.Contains(attacker))
                    continue;
                power += attacker.Attack;
                strongest = Math.Max(strongest, attacker.Attack);
            }
            // Leave The Dark Door in place if one hit after removal suffices.
            // Otherwise pay for every live copy to allow the second attacker.
            if (oneAttack && strongest < Enemy.LifePoints)
            {
                locks.AddRange(Enemy.GetSpells().Where(c => c.IsCode(CardId.TheDarkDoor) && c.IsFaceup() && !c.IsDisabled()));
                oneAttack = false;
            }
            // Save a discard when the Synchro can beat the lone attacker in battle
            // and the remaining damage wins after removing just the attack locks.
            bool battle = locks.Count > 0 && blockers.Count == 1 && blockers[0].IsAttack()
                && blockers[0].Attack >= 0 && blockers[0].Attack < synchroPower && (pair != null || WaterAttacker(Card))
                && !oneAttack && !Enemy.HasInSpellZone(CardId.SpiritBarrier, true, true)
                && !(HasUmi() && Bot.HasInSpellZone(CardId.StealthAttack, true, true))
                && power - blockers[0].Attack >= Enemy.LifePoints;
            var targets = battle ? locks : locks.Concat(blockers).ToList();
            if (power < Enemy.LifePoints || targets.Count == 0 || targets.Count > GetBrionacCosts().Count()
                || targets.Any(c => c.IsShouldNotBeTarget() || c.IsShouldNotBeMonsterTarget()))
                return null;
            return targets;
        }

        private IList<ClientCard> GungnirFinish(IList<ClientCard> pair)
        {
            if ((Active(CardId.Kairyu) && HasUmi()) || Bot.HasInSpellZone(_CardId.SkillDrain, true, true)
                || Enemy.HasInSpellZone(new[] { _CardId.SkillDrain, (int)Floodgate.Lose1Turn }, true, true))
                return null;
            var targets = SynchroFinish(pair);
            return targets != null && targets.Count <= 2 && !targets.Any(CanSurviveDestruction) ? targets : null;
        }

        private bool SummonGungnir()
        {
            // A stopped Penguin search can leave the Special Summoned Tuner
            // beside Raiho. Keep both unless destroying up to two cards wins.
            if (Card.Controller != 0 || Card.Location != CardLocation.Extra || Card.Data == null || !ExtraAllowed() || !Ready())
                return false;
            var pair = Util.GetSynchroMaterials(Bot.GetFaceupMonsters(), 7, 1, 1, false, false,
                c => c.IsCode(CardId.Penguin), c => c.IsCode(CardId.Raiho) && c.HasAttribute(CardAttribute.Water)).FirstOrDefault();
            if (pair == null || GungnirFinish(pair) == null)
                return false;
            AI.SelectMaterials(pair);
            return true;
        }

        private bool UseGungnir()
        {
            if (!WaterAttacker(Card) || !Ready() || ActivateDescription != Util.GetStringId(CardId.Gungnir, 0))
                return false;
            var targets = GungnirFinish(null);
            if (targets == null)
                return false;
            _removalFinisher = Card;
            _removalTargets = targets;
            _gungnirCosts = null;
            return true;
        }

        private IList<ClientCard> SelectGungnir(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            ChainInfo link = RouteLink();
            if (Duel.SolvingChainIndex != 0 || link == null || link.ActivateLocation != CardLocation.MonsterZone
                || link.ActivateDescription != Util.GetStringId(CardId.Gungnir, 0) || _removalFinisher == null
                || link.RelatedCard != _removalFinisher || Duel.GetCurrentChainCard() != _removalFinisher)
                return null;
            if (hint == HintMsg.Discard)
            {
                // SelectSubGroup excludes each selected card from later offers
                // but leaves it in the hand until the group is complete.
                if (_gungnirCosts == null)
                    _gungnirCosts = GetBrionacCosts().Where(cards.Contains).Take(_removalTargets.Count).ToList();
                var costs = _gungnirCosts.Where(cards.Contains).Take(max).ToList();
                return costs.Count >= min && (costs.Count > 0 || cancelable) ? costs : null;
            }
            if (hint == HintMsg.Destroy && min > 0 && min <= 2 && min == max)
            {
                var targets = _removalTargets.Where(cards.Contains).Take(min).ToList();
                return targets.Count == min ? targets : null;
            }
            return null;
        }

        private bool UseBrionac()
        {
            if (!Ready())
                return false;
            var targets = SynchroFinish(null);
            if (targets == null)
                return DefaultBrionacEffect();
            _removalFinisher = Card;
            _removalTargets = targets;
            return true;
        }

        private bool SummonBrionac()
        {
            if (!ExtraAllowed() || !EnemyBoard() || Card.Data == null || !Ready() || !GetBrionacCosts().Any()
                || Bot.HasInSpellZone(_CardId.SkillDrain, true, true) || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true))
                return false;
            var pair = Util.GetSynchroMaterials(Bot.GetFaceupMonsters().Where(Spare).ToList(), 6, 1, 1, false, false)
                .FirstOrDefault();
            // In the Extra Deck the dynamic ATK can still be zero. Keep Giga
            // unless the ordinary removal policy has a target or bouncing wins.
            int power = Card.Data.Attack + FieldAttackBonus(CardAttribute.Water);
            if (pair == null || (!base.GetBrionacTargets(Card).Any(c => !c.HasType(CardType.Normal)
                || c.GetDefensePower() >= power) && SynchroFinish(pair) == null))
                return false;
            AI.SelectMaterials(pair);
            return true;
        }

        // Lower values are preferred for First Penguin's discard and Seventh Tachyon's top-deck cost.
        private int KeepValue(ClientCard card)
        {
            if (Bot.Hand.Count(c => c.Id == card.Id) > 1 || Field(card.Id))
                return 0;
            if (card.IsCode(CardId.Tachyon) && !Hand(CardId.Kairyu) && !Active(CardId.Kairyu))
                return 65;
            if (card.IsCode(CardId.Gagagigo, CardId.Raiho, CardId.Penguin, CardId.Tachyon))
                return 10;
            if (card.IsCode(CardId.Atlantis) && !HasUmi() && Bot.HasInDeck(CardId.Ocean))
                return 90;
            if (card.IsCode(CardId.Whale, CardId.Kraken, CardId.Atlantis))
                return 20;
            if (card.IsCode(CardId.Kairyu, CardId.Jellyfish, CardId.Sonar) || (!HasUmi() && card.IsCode(CardId.Ocean, CardId.SeaStealthII)))
                return 100;
            return card.IsCode(CardId.StealthAttack, CardId.Reef) ? 70 : 50;
        }

        private int[] FindMonster()
        {
            if (!Hand(CardId.Kairyu) && !Active(CardId.Kairyu))
                return new[] { CardId.Kairyu, CardId.Jellyfish, CardId.Kraken, CardId.Whale, CardId.Atlantis };
            if (!Hand(CardId.Jellyfish) && !Active(CardId.Jellyfish))
                return new[] { CardId.Jellyfish, CardId.Atlantis, CardId.Kraken, CardId.Whale, CardId.Kairyu };
            if (!HasUmi())
                return new[] { CardId.Atlantis, CardId.Kraken, CardId.Whale, CardId.Jellyfish, CardId.Kairyu };
            return new[] { CardId.Whale, CardId.Kraken, CardId.Jellyfish, CardId.Kairyu, CardId.Atlantis };
        }

        private int[] FindSupport()
        {
            bool haveTrap = Bot.HasInHandOrInSpellZone(CardId.StealthAttack);
            if (!HasUmi() && (!CanRestore() || haveTrap || Duel.Turn > 1))
                return new[] { CardId.Ocean, CardId.SeaStealthII, CardId.StealthAttack, CardId.Reef };
            if (!haveTrap)
                return new[] { CardId.StealthAttack, CardId.Ocean, CardId.SeaStealthII, CardId.Reef };
            if (!Bot.HasInHandOrInSpellZone(CardId.Reef))
                return new[] { CardId.Reef, CardId.SeaStealthII, CardId.Ocean, CardId.StealthAttack };
            return Field(CardId.SeaStealthII) ? new[] { CardId.Ocean, CardId.Reef, CardId.StealthAttack, CardId.SeaStealthII }
                : new[] { CardId.SeaStealthII, CardId.Ocean, CardId.Reef, CardId.StealthAttack };
        }

        private bool BattleEmergency()
        {
            if (Duel.Player != 1 || Duel.Phase < DuelPhase.BattleStart || Duel.Phase > DuelPhase.Battle || Bot.LifePoints <= 0)
                return false;
            var threats = Enemy.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked).ToList();
            if (threats.Sum(c => Math.Max(0, c.Attack)) >= Bot.LifePoints)
                return true;
            // More bodies cannot stop a lethal piercing attack through an existing defender.
            var blockers = Bot.GetMonsters();
            return blockers.Any(c => c.IsDefense()) && threats.Any(c => PiercingMultiplier(c) > 0)
                && BattleDamageEstimate(VisibleAttacks(false), blockers) >= Bot.LifePoints;
        }

        private int Reinforcement(ClientCard card, bool emergency)
        {
            if (emergency)
            {
                if (card.IsCode(CardId.Whale) && !Active(CardId.Whale)) return -2;
                if (card.IsCode(CardId.Kraken) && !Active(CardId.Kraken)) return -1;
            }
            if (card.IsCode(CardId.Kairyu) && !Active(CardId.Kairyu)) return 0;
            if (card.IsCode(CardId.Jellyfish) && !Active(CardId.Jellyfish)) return 1;
            if (card.IsCode(CardId.Whale) && !Active(CardId.Whale)) return 2;
            if (card.IsCode(CardId.Kraken) && !Active(CardId.Kraken)) return 3;
            return card.IsCode(CardId.Gagagigo) ? 5 : 4;
        }

        private Move PendingMove(int source)
        {
            if (_pending == null || _link <= 0 || _pending.First.Source != source)
                return null;
            int current = Duel.SolvingChainIndex != 0 ? Duel.SolvingChainIndex : Duel.CurrentChain.Count;
            ChainInfo link = RouteLink();
            return current == _link && link != null && link.IsActivateCode(source)
                && !Duel.IsCurrentSolvingChainNegated() ? _pending.First : null;
        }

        private ClientCard PlannedSelection(int source, IList<ClientCard> cards, int hint)
        {
            Move move = PendingMove(source);
            if (move == null)
                return null;
            bool solving = Duel.SolvingChainIndex != 0;
            if (!solving && hint == HintMsg.Confirm && move.Reveal != 0)
                return cards.FirstOrDefault(c => c.Location == CardLocation.Extra && c.Id == move.Reveal);
            if (solving && hint == HintMsg.AddToHand && move.Target != 0 && source != CardId.Jellyfish)
                return cards.FirstOrDefault(c => c.Location == CardLocation.Deck && c.Id == move.Target);
            if (solving && hint == HintMsg.SpSummon && source == CardId.Jellyfish)
                return cards.FirstOrDefault(c => c.Location == CardLocation.Hand && c.Id == move.Target);
            if ((!solving && source == CardId.Penguin && (hint == HintMsg.Discard || cards.All(c => c.Location == CardLocation.Hand)))
                || (!solving && source == CardId.Jellyfish && hint == HintMsg.ToGrave)
                || (solving && source == CardId.Tachyon && hint == HintMsg.ToDeck))
                return cards.FirstOrDefault(c => c.Location == move.PayFrom && c.Id == move.Payment);
            return null;
        }

        protected override IList<ClientCard> SelectRoute(int source, IList<ClientCard> cards,
            int min, int max, int hint, bool cancelable)
        {
            if (max < 1 || min > max)
                return null;
            if (source == CardId.StealthKragen || source == CardId.KragenSpawn)
                return SelectKragen(cards, min, max, hint);
            if (source == CardId.Codaedalus && hint == HintMsg.ToGrave)
                return SelectCodaedalus(cards, min, max);
            if (source == CardId.Gungnir)
                return SelectGungnir(cards, min, max, hint, cancelable);
            if (source == CardId.Grampulse && min <= 1)
                return SelectGrampulse(cards, hint);
            var own = cards.Where(c => c != null && c.Controller == 0).Distinct().ToList();
            if (source == CardId.CoralAnemone && hint == HintMsg.SpSummon && min <= 1)
            {
                ChainInfo link = RouteLink();
                if (Duel.SolvingChainIndex != 0 || !CoralRevival(link) || Duel.GetCurrentChainCard() != link.RelatedCard)
                    return null;
                return Prefer(own.Where(c => c.Location == CardLocation.Grave).ToList(), min, max, CardId.Jellyfish, CardId.Kraken);
            }
            if ((source == CardId.SpiderShark || source == CardId.Lancer) && hint == HintMsg.RemoveXyz && min <= 1)
                return SelectBattleDetach(own, source);
            if (source == CardId.SpiderShark && hint == HintMsg.SpSummon && min <= 1)
                return SelectSpiderRevival(own);
            if (source == CardId.NightmareShark && min <= 1)
                return SelectNightmareShark(own, hint);
            if (source == CardId.InfiniteImpermanence && hint == HintMsg.Disable && min <= 1 && Duel.SolvingChainIndex == 0)
            {
                var target = cards.Where(c => c != null && c.Controller == 1 && c.IsFaceup() && c.Location == CardLocation.MonsterZone)
                    .OrderByDescending(Disruption).ThenByDescending(c => c.Attack).FirstOrDefault();
                return target != null ? new[] { target } : null;
            }
            ClientCard planned = min <= 1 ? PlannedSelection(source, own, hint) : null;
            if (planned != null)
                return new[] { planned };
            if (source == CardId.Reef && hint == HintMsg.SpSummon)
            {
                // SelectSubGroup may offer one pick per packet, including a finishable second pick.
                bool emergency = BattleEmergency();
                var picks = own.OrderBy(c => Reinforcement(c, emergency)).ThenBy(c => c.Location != CardLocation.Deck)
                    .GroupBy(c => c.CurrentCode).Select(g => g.First()).Take(Math.Min(2, max)).ToList();
                return picks.Count >= Math.Max(1, min) ? picks : null;
            }
            if (min > 1)
                return null;
            if (source == CardId.WhiteAuraWhale && hint == HintMsg.Remove)
            {
                ChainInfo link = RouteLink();
                if (link.ActivateLocation != CardLocation.Grave || Duel.GetCurrentChainCard() != link.RelatedCard
                    || link.ActivateDescription != Util.GetStringId(source, 1))
                    return null;
                var cost = own.Where(c => WhiteAuraCost(c, link.RelatedCard)).OrderByDescending(c => c.IsCode(CardId.Penguin))
                    .ThenBy(c => SonarTargets.Contains(c.Id)).FirstOrDefault();
                return cost != null ? new[] { cost } : null;
            }
            if (source == CardId.Kairyu && hint == HintMsg.AddToHand)
                return Prefer(own, min, max, FindSupport());
            if ((source == CardId.Sonar || source == CardId.Tachyon || source == CardId.Penguin) && hint == HintMsg.AddToHand)
                return Prefer(own, min, max, FindMonster());
            if (source == CardId.Sonar && hint == HintMsg.SpSummon)
                return Prefer(own, min, max, CardId.Gagagigo);
            if (source == CardId.Penguin && hint == HintMsg.Confirm)
                return Prefer(own, min, max, CardId.Brionac);
            if (source == CardId.Tachyon && hint == HintMsg.Confirm)
                return !Hand(CardId.Kairyu) && !Active(CardId.Kairyu) ? Prefer(own, min, max, CardId.DarkArk, CardId.Ark)
                    : Prefer(own, min, max, CardId.Ark, CardId.DarkArk);
            if ((source == CardId.Penguin && (hint == HintMsg.Discard || own.All(c => c.Location == CardLocation.Hand)))
                || (source == CardId.Tachyon && hint == HintMsg.ToDeck))
                return own.Count == 0 ? null : own.OrderBy(KeepValue).Take(1).ToList();
            if ((source == CardId.Jellyfish || source == CardId.Reef) && hint == HintMsg.ToGrave)
                return own.Count == 0 ? null : own.OrderBy(c => c.Location != CardLocation.Deck)
                    .ThenBy(c => c.Location != CardLocation.Hand).ThenByDescending(DefaultOnBecomeTarget)
                    .ThenByDescending(c => c.IsCode(CardId.SeaStealthII)).Take(1).ToList();
            if (source == CardId.Jellyfish && hint == HintMsg.SpSummon)
                return Prefer(own, min, max, Active(CardId.Kairyu) ? CardId.Whale : CardId.Kairyu, CardId.Whale, CardId.Raiho, CardId.Gagagigo, CardId.Kairyu, CardId.Atlantis, CardId.Jellyfish);
            if (source == CardId.StealthAttack && hint == HintMsg.ToField)
                return own.Count == 0 ? null : own.OrderByDescending(c => c.IsCode(CardId.Ocean) != Field(CardId.Ocean))
                    .ThenByDescending(c => c.Location == CardLocation.Grave).Take(1).ToList();
            if (source == CardId.StealthAttack && hint == HintMsg.Remove)
            {
                ClientCard rescue;
                ClientCard pending = PendingKraken(out rescue);
                if (pending != null)
                {
                    own.Remove(pending);
                    if (rescue != null && own.Contains(rescue))
                        return new[] { rescue };
                }
                ClientCard dragon = DrainTarget();
                if (dragon != null && own.Contains(dragon))
                    return new[] { dragon };
                if (NeedsNibiruRescue())
                {
                    // Nibiru tributes on resolution. Preserve the lock for the End Phase return.
                    return Prefer(own.Where(c => c.Location == CardLocation.MonsterZone && c.IsFaceup()
                        && c.HasAttribute(CardAttribute.Water) && !c.HasType(CardType.Token)).ToList(),
                        min, max, CardId.Kairyu, CardId.Jellyfish, CardId.Whale, CardId.Kraken,
                        CardId.Raiho, CardId.Gagagigo, CardId.Atlantis, CardId.Penguin);
                }
                if (SaveDefender() && own.Contains(Bot.BattlingMonster))
                    return new[] { Bot.BattlingMonster };
                if (pending == null && OpponentAttacking() && Duel.GetCurrentChainCard() != null
                    && RouteLink().ActivateDescription == Util.GetStringId(CardId.StealthAttack, 1)
                    && !SaveRevival() && !own.Any(DefaultOnBecomeTarget) && ThreatenedBackrow())
                {
                    // The cost offer may omit a monster considered at activation.
                    var safe = own.Where(c => c.Location == CardLocation.MonsterZone && c.IsFaceup()
                        && c.HasAttribute(CardAttribute.Water) && SafeReplay(Enemy.BattlingMonster, c)).ToList();
                    if (safe.Count != 0)
                        own = safe;
                    else if (cancelable)
                        return safe;
                }
            }
            if (source == CardId.Kraken && hint == HintMsg.ReturnToHand)
            {
                if (own.Count > 1)
                    own.RemoveAll(KeepSharkForBattle);
                var dragon = KrakenFinishReturn(own);
                if (dragon != null)
                    return new[] { dragon };
            }
            if ((source == CardId.StealthAttack && hint == HintMsg.Remove) || (source == CardId.Kraken && hint == HintMsg.ReturnToHand))
                return own.Count == 0 ? null : own.OrderByDescending(DefaultOnBecomeTarget)
                    .ThenByDescending(c => c == _temporaryMonster).ThenByDescending(Spare)
                    .ThenBy(c => c.IsCode(CardId.Kairyu)).ThenBy(c => c.Attack).Take(1).ToList();
            if (source == CardId.SeaStealthII && hint == HintMsg.SpSummon)
            {
                bool emergency = BattleEmergency();
                return own.Count == 0 ? null : own.OrderByDescending(c => Duel.Player == 1
                    && c.IsCode(CardId.Kraken) && !Active(CardId.Kraken) && Enemy.GetMonsterCount() > 0)
                    .ThenBy(c => c.Location != CardLocation.Grave).ThenBy(c => Reinforcement(c, emergency)).Take(1).ToList();
            }
            if (source == CardId.Whale && hint == HintMsg.SpSummon)
                return Prefer(own, min, max, CardId.Raiho);
            if ((source == CardId.Whale || source == CardId.Kraken) && hint == HintMsg.Destroy)
            {
                ClientCard target = PreventLethalTarget(cards);
                return target != null ? new[] { target } : Threat(cards, min, max);
            }
            if ((source == CardId.Ark || source == CardId.DarkArk) && hint == HintMsg.XyzMaterial)
                return Threat(cards, min, max);
            return null;
        }

        public override bool OnSelectYesNo(int desc)
        {
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link != null && link.ActivatePlayer == 0)
            {
                if (link.IsActivateCode(CardId.StealthAttack) && desc == Util.GetStringId(CardId.StealthAttack, 0))
                    return !Field(CardId.Ocean) || (Grave(CardId.SeaStealthII) && !Field(CardId.SeaStealthII));
                if (link.IsActivateCode(CardId.Penguin) && desc == Util.GetStringId(CardId.Penguin, 2))
                {
                    Move move = PendingMove(CardId.Penguin);
                    return move == null ? !Hand(CardId.Kraken) : move.SetPenguin;
                }
                if (link.IsActivateCode(CardId.Sonar) && desc == Util.GetStringId(CardId.Sonar, 0))
                {
                    Move move = PendingMove(CardId.Sonar);
                    return move == null || move.SummonNormal;
                }
                if ((link.IsActivateCode(CardId.Reef) && desc == Util.GetStringId(CardId.Reef, 0))
                    || (link.IsActivateCode(CardId.Jellyfish) && desc == Util.GetStringId(CardId.Jellyfish, 2)))
                    return true;
            }
            return base.OnSelectYesNo(desc);
        }

        public override int OnSelectOption(IList<int> options)
        {
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Whale) && options.Contains(1152))
                return options.IndexOf(1152); // Special Summon Raiho instead of taking it into the hand.
            return base.OnSelectOption(options);
        }

        private void LoseSharkTarget(ClientCard card)
        {
            if (card == _sharkAttacker)
                _sharkAttacker = null;
            if (Duel.CurrentChainInfo.Any(link => SharkAttackEffect(link) && link.Targets.Contains(card)))
                _sharkTargetLost = true;
        }

        public override void OnPosChange(ClientCard card, int previousPosition, int currentPosition)
        {
            base.OnPosChange(card, previousPosition, currentPosition);
            if ((currentPosition & (int)CardPosition.FaceDown) != 0)
                LoseSharkTarget(card);
        }

        public override void OnMove(ClientCard card, int previousControler, int previousLocation,
            int currentControler, int currentLocation)
        {
            base.OnMove(card, previousControler, previousLocation, currentControler, currentLocation);
            ObserveAttack();
            if (card != null && previousLocation == (int)CardLocation.MonsterZone
                && currentLocation != (int)CardLocation.MonsterZone)
            {
                _declaredAttacks.Remove(card);
                _summonedThisTurn.Remove(card);
                LoseSharkTarget(card);
                // Battle clears UnderAttack before the defender leaves. The same
                // attacker can declare again without an intervening prompt. A
                // chain removing the target before damage only allows a replay.
                if (_observedAttacker != null && card == Bot.BattlingMonster
                    && !Bot.UnderAttack && Duel.CurrentChain.Count == 0)
                    _defenderLeftAfterBattle = true;
            }
            RetireMenu();
            if (_pending != null && card != null && previousControler == 0 && currentControler == 0
                && card.Id == _pending.First.Payment && (CardLocation)previousLocation == _pending.First.PayFrom
                && (currentLocation == (int)CardLocation.Grave || currentLocation == (int)CardLocation.Removed))
            {
                _pending.CostObserved = true;
                Logger.DebugWriteLine("[Kairyu-Shin] Observed cost " + card.Id + " to " + (CardLocation)currentLocation);
            }
            if (card == _temporaryMonster)
                _temporaryMonster = null;
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link != null && link.ActivatePlayer == 1 && Duel.Player == 0 && Duel.Phase == DuelPhase.Main1
                && previousControler == 0 && previousLocation == (int)CardLocation.SpellZone
                && currentLocation == (int)CardLocation.Grave && card != null && card.IsCode(CardId.Ocean)
                && Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.Ocean) && c.RelatedCard == card))
                _oceanInterrupted = true;
            if (link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.SeaStealthII)
                && currentControler == 0 && currentLocation == (int)CardLocation.MonsterZone
                && (previousLocation == (int)CardLocation.Hand || previousLocation == (int)CardLocation.Grave))
                _temporaryMonster = card;
        }

        public override void OnNewTurn()
        {
            ResetAction();
            _expected = null;
            _temporaryMonster = null;
            _directAttack = false;
            _sharkAttacker = null;
            _sharkTargetLost = _sharkAttackRestricted = _battlePrevented = false;
            _peaceDraws = 0;
            if (Duel.Turn <= 1 || Duel.Turn > _noDamageThrough)
                _noDamageThrough = 0;
            _stealthUsed = _oceanInterrupted = false;
            _spentNegates.Clear();
            _summonedThisTurn.Clear();
            ResetAttacks();
            _used = Use.None;
            _summons = _specials = 0;
            _reefTurns = Duel.Turn <= 1 ? 0 : Math.Max(0, _reefTurns - 1);
            if (Duel.Turn <= 1)
                _validated = false;
            base.OnNewTurn();
        }

        private bool StealthBattle(ClientCard monster)
        {
            // The script checks printed Level, including Kairyu-Shin reduced to Level 4 by Ocean.
            return monster.Data != null && monster.Data.Level >= 5 && monster.HasAttribute(CardAttribute.Water)
                && Bot.HasInSpellZone(CardId.StealthAttack, notDisabled: true, faceUp: true) && HasUmi();
        }

        private bool StealthFinishPosition()
        {
            // Before trading the lock, check whether Dragon can clear the only
            // blocker with Stealth and leave Giga a decisive direct attack.
            if (!Card.IsDefense() || !CanPlanBattle() || Enemy.GetMonsterCount() != 1
                || !Enemy.GetFaceupMonsters().Any(c => c.HasType(CardType.Normal))
                || Enemy.HasInSpellZone(new[] { CardId.TheDarkDoor, (int)Floodgate.GravityBind,
                    (int)Floodgate.LevelLimitAreaB, CardId.VengefulBogSpirit, CardId.Stumbling }, true, true))
                return false;
            var dragon = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Kairyu) && !c.IsDisabled()
                && !c.Attacked && StealthBattle(c) && (c.IsAttack() || Duel.MainPhase.ReposableCards.Contains(c)));
            if (dragon == null || (Card.IsCode(CardId.Kairyu) && Card != dragon))
                return false;
            var giga = Card.IsCode(CardId.Gagagigo) ? Card
                : Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Gagagigo) && WaterAttacker(c));
            if (giga == null || giga.Attacked || giga.Data == null)
                return false;
            // A face-down Giga has not yet received Ocean's WATER bonus.
            int power = giga.IsFacedown() ? giga.Data.Attack + FieldAttackBonus(CardAttribute.Water) : giga.Attack;
            return power >= Enemy.LifePoints;
        }

        private bool Reposition()
        {
            if (PenguinDirectFinish())
                return false;
            // Keep Dragon in attack when Kraken can clear a stronger blocker
            // after the Battle Start revival.
            if (Card.IsCode(CardId.Kairyu) && Card.IsAttack() && HoldKrakenForGiga())
                return false;
            // After Stumbling, both current DEF values can be lower than the
            // blocker even when switching the pair back to attack wins.
            if (Card.IsDefense() && Duel.Player == 0 && Duel.Phase == DuelPhase.Main1
                && Bot.HasInSpellZone(CardId.StealthAttack) && !Field(CardId.StealthAttack) && HoldStealthForBattle())
                return true;
            if (Card == _sharkAttacker && Duel.Phase == DuelPhase.Main1)
                return Card.IsDefense();
            if (Card.IsFaceup() && (StealthBattle(Card) || (Active(CardId.Whale) && HasUmi() && Duel.Phase == DuelPhase.Main1)))
                return Card.IsDefense() && Card.Attack > 0;
            return DefaultMonsterRepos();
        }

        private bool CanSurviveDestruction(ClientCard defender)
        {
            if (!defender.IsFaceup() || defender.IsDisabled())
                return false;
            // Chaos MAX resists effect destruction. Do not assume both of
            // Chaotic's protections have been spent.
            if (defender.IsCode(CardId.Chaotic) || defender.IsCode(_CardId.BlueEyesChaosMAXDragon))
                return true;
            // Chengying can banish a graveyard card instead.
            return defender.IsCode(CardId.Chengying) && Enemy.Graveyard.Count > 0
                && !resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                && !Bot.HasInSpellZone(_CardId.ImperialIronWall, true, true)
                && !Enemy.HasInSpellZone(_CardId.ImperialIronWall, true, true)
                && !NecrovalleyActive();
        }

        public override bool OnPreBattleBetween(ClientCard attacker, ClientCard defender)
        {
            if (!base.OnPreBattleBetween(attacker, defender))
                return false;
            if (StealthBattle(attacker) && !defender.IsMonsterHasPreventActivationEffectInBattle()
                && !defender.IsMonsterInvincible() && !CanSurviveDestruction(defender))
                attacker.RealPower = Math.Max(attacker.RealPower, defender.RealPower + 1);
            return true;
        }

        public override int OnSelectPlace(int cardId, int player, CardLocation location, int available)
        {
            if (player == 0 && location == CardLocation.MonsterZone && cardId == CardId.CoralAnemone
                && (available & Zones.ExtraMonsterZones) != 0)
                return available & Zones.ExtraMonsterZones;
            if (player != 0 || location != CardLocation.SpellZone || (available & Zones.SpellZones) == 0)
                return base.OnSelectPlace(cardId, player, location, available);
            // Avoid an observed negated column, then avoid opposing set cards
            // without making assumptions about their hidden identity.
            int column = Enumerable.Range(0, 5).Where(i => (available & (1 << i)) != 0)
                .OrderBy(i => infiniteImpermanenceNegatedColumns.Contains(i))
                .ThenBy(i => Enemy.SpellZone[4 - i] != null && Enemy.SpellZone[4 - i].IsFacedown())
                .First();
            return 1 << column;
        }

        public override bool OnSelectBattleReplay()
        {
            var attacker = Bot.BattlingMonster;
            if (SpiritStopsDirect())
                return base.OnSelectBattleReplay();
            // GameAI clears CanDirectAttack for a replay with defenders.
            if (attacker != null && attacker == _sharkAttacker && attacker.IsAttack() && attacker.Attack > 0)
                return true;
            return (_directAttack && attacker != null && attacker.HasAttribute(CardAttribute.Water)
                && attacker.Attack > 0) || base.OnSelectBattleReplay();
        }

        public override BattlePhaseAction OnBattle(IList<ClientCard> attackers, IList<ClientCard> defenders)
        {
            if (SpiritStopsDirect())
                return base.OnBattle(attackers, defenders);
            var lethal = attackers.Where(c => c.CanDirectAttack && Enemy.LifePoints > 0 && c.Attack >= Enemy.LifePoints)
                .OrderByDescending(c => c.Attack).FirstOrDefault();
            return lethal != null ? AI.Attack(lethal, null) : base.OnBattle(attackers, defenders);
        }

        public override ClientCard OnSelectAttacker(IList<ClientCard> attackers, IList<ClientCard> defenders)
        {
            if (defenders.Count == 0)
                return null;
            var direct = SpiritStopsDirect() ? null : attackers.Where(c => c.CanDirectAttack && c.HasAttribute(CardAttribute.Water))
                .OrderByDescending(c => c.Attack).FirstOrDefault();
            return direct ?? SpiritBarrierLead(attackers, defenders) ?? StealthAttacker(attackers);
        }

        private ClientCard SpiritBarrierLead(IList<ClientCard> attackers, IList<ClientCard> defenders)
        {
            if (defenders.Count != 1 || !defenders[0].IsFaceup() || !defenders[0].HasType(CardType.Normal)
                || !SpiritStopsDirect() || Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true) || Enemy.LifePoints <= 0)
                return null;
            // Spend the weaker attack when only the stronger direct hit wins.
            if (attackers.Count == 2 && attackers.Any(c => c.Attack >= Enemy.LifePoints)
                && !defenders[0].IsMonsterInvincible() && !defenders[0].IsMonsterDangerous())
            {
                var lead = attackers.FirstOrDefault(c => c.Attack < Enemy.LifePoints && c.Attack > defenders[0].GetDefensePower());
                if (lead != null)
                    return lead;
            }
            // Keep Giga's direct hit when Dragon already clears the blocker.
            if (!HasUmi() || !attackers.Any(c => c.IsCode(CardId.Gagagigo) && c.Attack >= Enemy.LifePoints))
                return null;
            return attackers.FirstOrDefault(c => c.IsCode(CardId.Kairyu) && !c.IsDisabled()
                && c.Attack > defenders[0].GetDefensePower());
        }

        private ClientCard StealthAttacker(IEnumerable<ClientCard> attackers)
        {
            // Break the largest wall at the start of damage so weaker attackers
            // can still connect. Prefer the lowest-power eligible attacker.
            return attackers.Where(StealthBattle).OrderBy(c => c.Attack).FirstOrDefault();
        }

        public override BattlePhaseAction OnSelectAttackTarget(ClientCard attacker, IList<ClientCard> defenders)
        {
            if (attacker.CanDirectAttack && attacker.HasAttribute(CardAttribute.Water) && !SpiritStopsDirect())
                return AI.Attack(attacker, null);
            return base.OnSelectAttackTarget(attacker, defenders);
        }

        public override CardPosition OnSelectPosition(int cardId, IList<CardPosition> positions)
        {
            if ((cardId == CardId.Jellyfish || cardId == CardId.Kraken) && CoralRevival(Duel.GetCurrentSolvingChainInfo())
                && positions.Contains(CardPosition.FaceUpAttack))
                return CardPosition.FaceUpAttack;
            if ((cardId == CardId.NightmareShark || cardId == CardId.Grampulse || cardId == CardId.Lancer
                || cardId == CardId.Fortress || cardId == CardId.WhiteAuraWhale || cardId == CardId.SpiderShark || cardId == CardId.Gungnir)
                && positions.Contains(CardPosition.FaceUpAttack))
                return CardPosition.FaceUpAttack;
            if (positions.Contains(CardPosition.FaceUpDefence) && (cardId == CardId.Penguin ||
                ((cardId == CardId.Jellyfish || cardId == CardId.Raiho || cardId == CardId.Kraken) && (Duel.Player == 1 || Duel.Turn == 1))))
                return CardPosition.FaceUpDefence;
            return base.OnSelectPosition(cardId, positions);
        }
    }
}
