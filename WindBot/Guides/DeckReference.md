# WindBot deck reference

[WindBot quick start](../README.md) · [Write an executor](ExecutorAuthoring.md) · [Inspect a duel](ExecutorAuthoring.md#duel-traces) · [Registered sources](../Game/AI/Decks/) · [Deck-specific tools](../Tools/Executors/)

Look up a deck by its exact registration. Commands on this page run from the **workspace root**. Save each check in a fresh `Artifacts/<Deck>/<run>/` directory, using the exact registration. Multi-deck comparisons go in `Artifacts/Batches/<run>/`. Each example selects its card database explicitly. In native examples, replace `D:/YourGame` with the installation whose database, scripts and server you intend to test.

| Deck or topic | What you can check |
| --- | --- |
| [Guide openings](#guide-openings-and-prompt-checks) | Standard variants, callback checks and fixed-hand duels |
| [Planner comparisons](#planner-comparisons-in-arena) | Results by opponent, decision notes and open issues for each tested revision |
| [Existing bots in Arena](#existing-bot-comparisons-in-arena) | Before and after results by opponent for ten revised executors |
| [The Crimson King](#the-crimson-king) | RDA planner scheduling, fixed hands and frozen memory settings |
| [Toon](#toon) | FTK priority, Ultimate damage, Mind Scan and Link decisions |
| [Mikanko](#mikanko-executor) | Ohime continuations, post-Storm and Cyber Slash scenarios |
| [Rush Duel](#rush-duel) | Eight registrations, card effects, prompt allocations and rematch cleanup |
| [Metalmorph and Odion](#personal-executor-checks) | Effect selection, prompt ownership and the rejected Odion candidate |
| [Witchcraft 2026](#witchcraft-2026-executor) | Planner, graveyard effects and fixed-opening guide |
| [Voiceless](#voiceless-voice-routes-and-recovery) | Ritual setup and recovery after interruption |
| [Sky Striker 2026](#sky-striker-2026-executor) | Planner, battle, recovery and mirror fixtures |
| [Destiny Board](#bakura--destiny-board) | Bakura's Standard data and native scenarios |
| [Blue-Eyes 2025](#blue-eyes-2025) | Spirit revival targets, Tyrant Dragon trap selection and callback checks |
| [Shaddoll 2025](#shaddoll-2025-executor) | Lev/Void routes, quick Fusions, suite and match records |
| [Import provenance](#executor-origins) · [Recorded comparisons](#recorded-validation-and-arena-results) | Revisions, tested binaries and opponent-specific results |

## Guide openings and prompt checks

The [YGO Tactics index](https://ygotac.com/combo_list/) supplies reference positions. [Fire King Sanctuary](https://fire-king.arqalite.org/index.html) and [YGOCombo](https://www.ygocombo.com/guides/) give additional starting hands. The executable lists use the repository's Standard pool. Check the actual list before assuming that every package, restriction or alternate line from another format applies.

| Group | Registrations under review | Decision to inspect |
| --- | --- | --- |
| Tribute and battle | `Kairyu-Shin`, [`DarkTimeWizard`](#darktimewizard-review-hold), `FlameSwordsman`, [`BES`](#bes-review-hold), `AncientGear`, `Tenpai` | Check reduced Levels, coin outcomes, equips and attack order. |
| Fusion | `Chimera`, `GemKnight`, `Invoked`, `Lunalight`, `CyberDragonFusion`, `Darklord` | Save the intended material or opposing-turn Fusion before extending. |
| Synchro and Spell Zones | `Angelechy`, `WhiteForest`, `WhiteForestAzamina` | Check column and back-row space before moving a monster into a Spell Zone. |
| Xyz and rank changes | `PhantomKnights`, `Tachyon`, `Springans`, `DoomZ` | Follow the detached or equipped card into its next location. |
| Graveyard and tribute costs | `Vampire`, `FireKing`, `Memento`, `Ogdoadic`, `Rikka`, `Mitsurugi` | Check what was sent, destroyed or tributed and whether the effect resolved. |
| Alternative costs and engines | `ClownCrew`, `VanquishSoul`, `MagnetWarrior`, `GMX`, `SacredBeastFiendsmith`, `Cubic`, `CubicVajra` | Check the available scales, attributes, revivals and engine-specific restrictions. |

Keep `CyberDragon` and `SacredBeast` available for their original game plans. The train and Fiendsmith packages have separate registrations because their starters, material priorities and Extra Decks differ. White Forest's Azamina build also has separate Fusion costs. The two Cubic variants share common decisions. The Standard `CubicVajra` list retains Wave and two Unifications.

For the [Vajra routes](https://www.ygocombo.com/guides/cubic-vajra/), use
`Deck=CubicVajra` with `DeckFile` pointing to the absolute path of the
[alternate list](../Tools/Executors/CubicVajra/AI_CubicVajra.ydk). Both clients
and the server must recognize its printing and the server needs matching Lua.
The [opening fixtures](../Tools/Executors/CubicVajra/vajra-openings.json)
check two Fusion orders. The early Vagrada line recycles its materials
before Infinity. The Infinity opener holds Vajra for the revived Vijam and
the first Vagrada. The Vajra and Vijam hand can finish without Dimension.
These fixtures require the alternate list and are outside the Standard run.

Infinity can save its removal when the only opposing card is a resolving
spell or trap that will leave play anyway. Destroying Feather Duster
does not protect the back row. A live field, continuous or equip card
can still be worth removing. All 13 ordered hands passed again. In separate
80-match tests with the same alternate list and matching data the original
executor won 25 matches, the first update won 41 and this change won 37.
Against Swordsoul the count fell from 13 to eight. Only one of the later
Swordsoul duel losses showed this decision. The replay review found
overlapping Fusion effects that still need work.

For Standard prompt regressions run
`python WindBot/Tools/check_executor_scenarios.py --deck CubicVajra` from the
workspace root after a Debug build.

For existing bots, Light and Darkness Ritual maps to `ChaosRitual`, Living Dead to `Pumpking`, Temple of the Kings to `Odion`, Blue-Eyes to `Blue-Eyes_2025` and the Shaddoll guide to `Shaddoll_2025`. The current [`RaiseMoon` implementation](#raisemoon) separates draw, stacking, search and recovery prompts. `Yummy` accepts its former launch name through the [launch aliases](../AGENTS.md#executor-names-across-imports). The independent Voiceless implementation remains in use.

### Run the checks

Use a Visual Studio Developer PowerShell, .NET Framework 4.8 and 64-bit Python 3.11+ from the workspace root. Rebuild after changing source. The offline checks use the bundled English Standard card database.

```powershell
msbuild WindBot/WindBot.sln /p:Configuration=Debug /p:Platform="Any CPU"
msbuild WindBot/WindBot.sln /p:Configuration=Release /p:Platform="Any CPU"
python WindBot/Tools/check_card_ids.py
python WindBot/Tools/check_executor_scenarios.py --configuration Debug
python WindBot/Tools/check_executor_scenarios.py --configuration Release
python WindBot/Tools/check_executor_scenarios.py --deck Yummy --deck RaiseMoon
python WindBot/Tools/check_executor_scenarios.py --deck MagnetWarrior
```

The card check verifies grouped constants, English names and actual YDK printings. Pass registrations explicitly to include files that have lost their section headings. The [registration audit](ExecutorAuthoring.md#audit-executor-registrations-offline) separately shows which cards have dedicated decisions, shared handlers or no exact match. The [scenario runner](../Tools/check_executor_scenarios.py) compiles its listed harnesses in temporary directories, using a separate database copy per process. Logs go to `Artifacts/<Deck>/scenarios-<unique>/` for one deck or `Artifacts/Batches/` for several. These cases simulate legal offers and callback order. The fixtures can miss unmodeled prompts.

For a real duel use an explicitly trusted, loopback-only x64 server compatible with the native smoke runner and a matching Standard Lua archive. Replace the two installation paths in this example. The runner verifies the database and archive against the repository's provenance. A host missing the Lua method `Card.IsCardType` can fail during Angelechy Verdict even if the script archive matches.

```powershell
python WindBot/Tools/check_route_openings.py --bot-exe WindBot/bin/Debug/WindBot.exe --server D:/YourGame/loopback/ygoserver.dll --database DeckWorkshop/Data/standard/cards.cdb --scripts D:/YourGame/Data/script.zip --deck GemKnight --deck Memento
```

Omit the repeated `--deck` options to run all registered [opening fixtures](../Tools/Executors/). The Debug log supplies the observed hand, ordered movement milestones and cards required on the next opposing draw. Extra cards are allowed. Check `Artifacts/<Deck>/openings-<unique>/` for one deck or `Artifacts/Batches/` for several. Each report records inputs and results.

The run keeps the original database and script archive in `inputs/`. After a successful check, the tool removes identical server copies. Failed checks retain their files.

Different lines can share a hand or finish on the same board. A passing fixture establishes only its own milestones. Use [Arena matches](#existing-bot-comparisons-in-arena) for shuffled comparisons.

### B.E.S. review hold

The [B.E.S. guide](https://www.masterduelmeta.com/articles/guides/bes-talset)
explains Gray Layer and the protection plan. Its suggested finish uses
Extra Deck choices outside this Vic Viper list. The [Derringer and Zelos
opening](https://archetypesnexus.com/pages/B.E.S.%20Deck%20Analysis.html)
covers one route. Keep `Deck=BES` available for explicit play and withhold the
Solo entry until the supplied engine has step-by-step alternate starts,
interruption responses and recovery lines.

### DarkTimeWizard review hold

`DarkTimeWizard` is registered as `NotFinished` and withheld from Solo. The original
YDK and tactical handlers remain available through an explicit `Deck=DarkTimeWizard`
launch. The older `Deck=TimeWizard` command also works. The [Knight opening](https://www.pojo.com/alligators-dragon-knight/)
covers a setup with Panther. The [Sleepy Scapegoats line](https://yugioh-minor-labo.hatenablog.com/entry/course-time-dark-wizard)
and [IMPH two-card routes](https://www.ygocombo.com/combo/1766/) need cards
outside the current list, including Sleepy Scapegoats. Keep those variants
separate. Revisit Solo after the current engine has detailed starter, coin
outcome, interruption and recovery lines with native evidence.

## Planner comparisons in Arena

From the repository root, run the [prompt and native opening checks](#guide-openings-and-prompt-checks)
for the named deck. Arena rows below use 20 shuffled best-of-three matches
per opponent per version with both launch seats balanced. Scores are server
match wins for the named executor against frozen opponents at `73048743`.
The first number is the predecessor and the second is the revision. The
database, scripts and lists stayed fixed. The shuffles were independent.
Each matchup is a small sample. Follow a deck name for tested lines
and limitations. Check play order in [Duel review](../../Arena/README.md#structured-duel-traces).
[DoomZ](#doomz) and [ClownCrew](#clowncrew) have separate notes pending comparison.

| Revision | CyberDragon | SacredBeast | TheCrimsonKing | Swordsoul |
| --- | --- | --- | --- | --- |
| [Yummy](#yummy) | 19 → 20 | 6 → 7 | 1 → 2 | 9 → 13 |
| [Kairyu-Shin](#kairyu-shin) | 16 → 18 | 5 → 9 | 4 → 8 | 9 → 6 |
| [RaiseMoon](#raisemoon) | 20 → 20 | 14 → 12 | 14 → 13 | 16 → 19 |
| [Shaddoll_2025](#shaddoll_2025) | 18 → 20 | 4 → 8 | 7 → 15 | 7 → 8 |
| [CyberDragonFusion](#cyberdragonfusion) | 1 → 5 | 1 → 3 | 3 → 2 | 1 → 6 |
| [SacredBeastFiendsmith](#sacredbeastfiendsmith) | 18 → 20 | 7 → 7 | 3 → 12 | 8 → 12 |
| [WhiteForest](#whiteforest) | 20 → 20 | 2 → 6 | 9 → 6 | 9 → 14 |
| [WhiteForestAzamina](#whiteforestazamina) | 18 → 19 | 2 → 2 | 3 → 10 | 6 → 11 |
| [VanquishSoul](#vanquishsoul) | 16 → 17 | 0 → 2 | 2 → 4 | 4 → 5 |
| [AncientGear](#ancientgear) | 11 → 13 | 1 → 1 | 6 → 4 | 4 → 3 |
| [Blue-Eyes_2025](#blue-eyes_2025) | 19 → 20 | 13 → 13 | 2 → 6 | 8 → 5 |
| [DarkMagician](#darkmagician) | 16 → 17 | 8 → 4 | 3 → 2 | 5 → 8 |
| [GemKnight](#gemknight) | 12 → 19 | 1 → 5 | 4 → 5 | 4 → 4 |
| [Pumpking](#pumpking) | 18 → 20 | 5 → 11 | 4 → 5 | 4 → 10 |
| [Chimera](#chimera) | 19 → 20 | 5 → 2 | 6 → 5 | 9 → 13 |
| [Ogdoadic](#ogdoadic) | 19 → 20 | 2 → 7 | 2 → 11 | 8 → 15 |
| [Tachyon](#tachyon) | 19 → 20 | 6 → 5 | 10 → 6 | 9 → 10 |
| [Invoked](#invoked) | 10 → 19 | 2 → 6 | 2 → 5 | 5 → 9 |
| [Springans](#springans) | 18 → 19 | 4 → 2 | 2 → 3 | 11 → 9 |

### Yummy

The [Cupsy Way lines](https://ygotac.com/yummy_combo/) depend on the spare
discard, available Cat material and whether the Normal Summon remains.
The bounded search compares those costs with keeping a live Herald or Way.
A changed Level or Tuner flag can rule out the Elf route before the
executor commits its materials. Six stock openings have native evidence.
The two Solfachord branches require a separate package. Going second
against the Crimson King remains weak. Keep the existing Solo level.

### Kairyu-Shin

Use `Deck=Kairyu-Shin` to launch Umi Control. `Deck=Umi` remains a launch alias.

The [Umi control openings](https://www.masterduelmeta.com/articles/guides/umi-control-guide-metrona)
weigh an immediate Kairyu-Shin lock against recovering the field spell
and saving a WATER response. With Fossil Dyna active, Kraken in hand
cannot be counted as a live Special Summon. The dispatcher can still
choose a legal Normal Summon. The [Kairyu-Shin tests](../Tools/Executors/Kairyu-Shin/)
cover these choices and paid costs. The Swordsoul result declined.
Fifth-summon Nibiru recovery and alternate Reef timing need more evidence.

### RaiseMoon

The [Raise Moon guide](https://www.ygocombo.com/guides/raise-moon/)
includes Xyz ladders that compete for the same materials. The executor
compares their disruption and damage with keeping resources. Once White
Phantom Beast resolves, later summons and replacement Xyz Monsters must
also respect its direct attack restriction. The [checks](../Tools/Executors/RaiseMoon/)
cover that restriction and its exception. Across three revisions of the Standard
list, 58 guide entries matched exactly and 30 passed with adaptations.
Six ended differently, seven were partial and eight lacked a required
setup. Fourteen needed list changes and two sources were blocked.
The first planner comparison stayed at 64 wins in 80 matches.

Each copy of City can draw independently. The planner checks for a live
caster and keeps room for follow-up spells before playing a second copy.
Ordered duels confirmed two separate draws with Bets and a fresh Cielo
draw on the following turn. Zeus keeps its materials when its own wipe
is already the last live chain link. A response can change that decision.

The optional [Showdown list](../Tools/Executors/RaiseMoon/AI_RaiseMoonShowdown.ydk)
uses the same executor. Two copies of The Twinkling Lights of Raise Moon take
the slots of one Pot of Desires and one Sacred Sword of Seven Stars. One
Showdown replaces the third JACKPOT. Gradielle stays available for games
that need its effect. Use `Deck=RaiseMoon` with an absolute `DeckFile` for
this list. Both clients need the same card data for 101308041 and 101308064,
and the server needs the matching scripts. The stock list works on Standard.

The [new cards](https://game-blog.net/2026/12/22/raise-moon-cielo-showdown-mabataki/)
change both the opening and the battle phase. Twinkling can draw out a
negation before another copy returns a threat to the Deck. The executor
tracks which effect it has used and whether the opponent activated a
monster effect. Showdown weighs cards in hand against unknown cards from
the top of the Deck. It checks the actual attached materials before choosing
double ATK, a 3,000 LP reduction or the five-name attack line. The LP
reduction can win from Defense Position. Targeted removal leaves protected
monsters in the forecast. JACKPOT can still choose them without targeting.

From the workspace root after building Release, run
`python WindBot/Tools/check_executor_scenarios.py --configuration Release --deck RaiseMoon`
for the stock callback checks. The [eleven additional cases](../Tools/Executors/RaiseMoon/showdown-openings.json)
are ordered duel recipes with specified draws and opposing setups. Eight
won and three verified deliberate holds in losses. They require a separate
compatible duel host and are outside the stock scenario command.

### Shaddoll_2025

Use `Deck=Shaddoll_2025`. Older launch commands using `Deck=Shaddoll2025` still select this list.

The [Shaddoll guide](https://ygotac.com/shaddoll_combo/) gives several
Fusion lines for the same opening. The search tracks successful Extra
Deck summons through removal and stops crediting an incompatible Grysta
or Lev follow-up. A failed summon leaves that option open. The
[regressions](../Tools/Executors/Shaddoll_2025/) distinguish paying for
a play from resolving it. The final rerun included 11 maintained openings,
five guide cases and five focused native cases. Earlier branch checks
cover a wider range of hands and alternate lists. Keep the existing Solo
level while the weaker Sacred Beast and Swordsoul matchups are reviewed.

### CyberDragonFusion

The [Cyber Dragon lines](https://ygotac.com/cyber-dragon_combo/) compete
for the Normal Summon, open zones, graveyard material and a chance to
attack. When the main route stops, Repair Plant can find an unused Core.
A spare Machine can make Knight to enable Regulus. The
[focused tests](../Tools/Executors/CyberDragonFusion/) exercise those
responses with both a set Plant and one in hand. The guide review credited
19 adapted branches. Another 21 need different lists and one needs more
card data. Treat summon limits, column-dependent plays and exposure to
contact Fusion as unresolved. The previous revision won 18 of 80 matches.
This one won 16, up from six on the frozen predecessor. Keep the current
level and review further losses before drawing conclusions.

### SacredBeastFiendsmith

The [Sacred Beast lines](https://ygotac.com/sacred-beasts_combo/) and
Fiendsmith package compete for material, a Normal Summon and free zones.
The executor weighs early protection against a longer setup. Varudras
can save its second material when a negated activation will already leave
the field. An established field spell can remain worth removing. During
battle, Varudras keeps a weak attack target for lethal and can destroy a
stronger blocker. The [dispatcher checks](../Tools/Executors/SacredBeastFiendsmith/)
also exercise Hamon protection and attack replays. The review counted
16 adapted branches, three different results, seven list conflicts and
one untested branch. On the opposing turn Combined Assault now preserves
a duplicate in hand when it can revive the same monster. Hamon can protect
the field while Uria can answer an exposed permanent. The latest build and
its immediate integrated predecessor each won 51 matches. It won three more
against TheCrimsonKing and three fewer against SacredBeast. An earlier
build won 55 but missed the battle decisions above. Keep the existing Solo level.

### WhiteForest

The [White Forest guide](https://ygotac.com/white-forest_combo/)
shares starters with the Azamina list. The executor prices spell payments
and compares two-material Synchro routes. A set Filia can still summon
Vengeance through a full back row. Normal Summoning Silvy first can close
a winning line. The [checks](../Tools/Executors/WhiteForest/) exercise
the set and hand copies with reversed option orders, Droll and Skill Drain.
Six guide openings passed on the serial rerun. Under load a fallback
missed one opening. The Crimson King result declined. Keep the current
Solo level pending further tests.

### WhiteForestAzamina

The [Azamina lines](https://ygotac.com/white-forest-azamina_combo/)
plan Hallowed payments, graveyard costs and a follow-up separately from
the shared White Forest starters. The [tests](../Tools/Executors/WhiteForestAzamina/)
include the same set Filia decision as WhiteForest. Five indexed lines
and one additional Witch line were verified on the combined build. Some
cold starts used the tactical fallback. The revised executor still managed
only two wins against Sacred Beast. The deck and Solo level are unchanged.

### VanquishSoul

The [Vanquish Soul routes](https://ygotac.com/vanquish-soul_combo/)
balance the attributes left to reveal against damage and tag choices.
Razen now checks opposing Extra Monster Zones as well as Main Monster
Zones before committing to a column. The [checks](../Tools/Executors/VanquishSoul/)
also protect friendly monsters. Eight branches have adapted evidence.
Twelve ended differently, eight need other lists, ten were inaccessible
and eight are untested. The version before the column correction won
33 of 80, compared with 28 here and 22 before the new planner. Keep
the current level. The K9 packages still need separate testing.

### AncientGear

The [Ancient Gear routes](https://ygotac.com/ancient-gear_combo/)
require different Fusion payments depending on which pieces are already
in hand. The [checks](../Tools/Executors/AncientGear/) cover drawn Babel
and starter recovery. The review found 19 adapted lines, three wins before
the expected endpoint, four different outcomes, ten list conflicts and
three untested cases. There is no evidence of an overall gain in the
shuffled run. The planner won 21 of 80, compared with 22 on the original.
Keep the current difficulty and investigate the Sacred Beast losses.

### Blue-Eyes_2025

Use `Deck=Blue-Eyes_2025`. Older launch commands using `Deck=BE2025` still select this list.

The [Blue-Eyes guide](https://ygotac.com/blue-eyes_combo/) and
[additional openings](https://www.ygocombo.com/guides/blue-eyes/)
include different Extra Deck packages. The planner tracks the materials
for Spirit and Magia, pays for protection only when the threatened route
is still live and checks the current zone before extending. If Kaibaman
the Legend is negated, Sage can send it to the Graveyard and summon
Blue-Eyes White Dragon from the Deck. Deep-Eyes can find Maiden of White
when the hand already has Effect Veiler.

Under Colossus the bot can set Roar of the Blue-Eyed Dragons through
True Light. It keeps the selection tied to True Light's resolving link
even when another effect chains to it. Flipping True Light alone still
requires a separate activation offer. The bot checks whether Necrovalley
prevents revival before choosing a hand or Graveyard target.

For separate tests, use `Deck=Blue-Eyes_2025` and an absolute `DeckFile` pointing
to [Primite](../Tools/Executors/Blue-Eyes_2025/AI_Blue-Eyes_2025Primite.ydk) or
[Sora](../Tools/Executors/Blue-Eyes_2025/AI_Blue-Eyes_2025Sora.ydk). The latter uses a
[different Extra Deck](https://note.com/sora0403/n/n5ec8a3fabe92).
The stock review found six adapted routes and four different outcomes.
Primite matched three routes exactly and Sora had four adaptations.
In a separate comparison against `3d0c62ed`, the stock bot won 46 of 80
matches, up from 40. In 24 ordered Sacred Beast chain tests it won four,
down from six. The Solo level remains LV5.

### DarkMagician

The [Dark Magician openings](https://ygotac.com/dark-magician_combo/)
include several ways to spend the Normal Summon. If no Windwitch tuner
remains in the deck, Ice Bell can still enable Glass Bell and Snow Bell
from hand. Against Winda, Ice Bell alone can finish at 500 LP. After
Pharaoh’s Servant attacks, Gaze can create a second attack with Dragoon.
The [dispatcher checks](../Tools/Executors/DarkMagician/) cover cases
where a summon lock, damage prevention or the field rules out that play.

When Apprentice Illusion Magician can discard Dark Magician for Gaze,
the bot considers that line before Glass Bell restricts summons to WIND.
If the server offers the summon of Dark Magician of Destruction, the bot
can also banish its own face-down Apprentice to recover a search. It keeps
the defender when Colossus blocks that search. Against Red Dragon
Archfiend's Chains, Gaze can move the targeted Pharaoh's Servant out of
the way and preserve Dragoon's negate.

For the other engine, pass `Deck=DarkMagician` with `DeckFile` set to the
absolute path of the [Azamina list](../Tools/Executors/DarkMagician/AI_DarkMagicianAzamina.ydk).
The stock list retains Windwitch. The Azamina planner checks Necrovalley
before counting on Charmer Quartet to revive two monsters. Native duels
confirmed both revival pairs without Necrovalley. The active and disabled
Necrovalley cases for Quartet use simulated prompts.

In a separate comparison against `dccbcfac`, the revised stock bot won
33 of 80 matches, up from 29. Against Sacred Beast it won 2 of 20,
down from 4. The small samples leave the Solo level unchanged.

### GemKnight

The [Gem-Knight openings](https://ygotac.com/gem-knight_combo/) share
Fusion materials with the Fiendsmith lines. The planner compares available
searches and summons before spending them. Shadow now keeps an open attack
for lethal and avoids paying for a revival that Lancea or Necrovalley would
block. The [dispatcher checks](../Tools/Executors/GemKnight/) cover the
same hand at different opposing LP totals and with banishing restricted.

The branch review counted 22 adapted lines, seven different results and
16 list conflicts. The final round included seven maintained openings and
five guide sequences. Nineteen of the 33 wins came against CyberDragon.
The other three opponents still won most matches. Keep the existing level.

A later masked loss showed the bot passing with no monsters against
5,000 visible ATK at 4,600 LP. After its engine plays are exhausted,
it can now set Lazuli while retaining Veiler. The healthy LP control
keeps the card in hand. This change followed the shuffled trial.

### Pumpking

The planner compares Delta starters, Graveyard payments and Rank 6
options with keeping an attacker. Eleven of 23 reviewed lines matched
exactly and eleven used adaptations. The Red-Eyes package is separate.
The 46-win trial preceded one further correction. After Uni-Zombie's
mill resolves, Varudras cannot contribute to a direct attack unless it
is a Zombie. Samuel can take Attack Position to finish the duel. The
negated-mill control leaves Varudras available.

### Chimera

The planner weighs Mirror, Gazelle and Patchwork routes, including
the cost of keeping a Fusion for the opposing turn. Seventeen of 68
reviewed lines passed with adaptations. Eleven played differently, 39
used other cards and one source was blocked. The trial gained a single
match overall and fell against Sacred Beast. Follow-up battle checks
require King, Lars, Dragostapelia, Guardian Chimera and Illusion Beast
to choose lethal damage in either legal target order.

### Ogdoadic

The planner compares Reptile starters, tribute costs, revival targets
and a stop before exposing another body. The 53-win trial preceded
additional tests for lone Nauya when a search cannot finish, Murakumo
attack targets and the post-damage window for Prayers. All 18 tracked
openings passed on the follow-up. A separate S:P wipe case remains open.

### Tachyon

The planner compares Rank 8 routes with the resources left after
Seventh, Cloud and Bystial effects. The trial lost three matches
overall. Its largest drop came against TheCrimsonKing. Subsequent
regressions cover two attacks that win without an overlay and an
empty field where setting Ash can block lethal despite Regained.
Draglubion's attack restriction still limits the damage estimate.
Repeat the shuffled comparison before adjusting difficulty.

### Invoked

The planner compares Invocation materials in each Graveyard with
keeping resources for Mechaba. Aleister's combat boost checks the
actual recipient. Twelve of 58 source rows passed with adaptations
in an earlier review. The 39-win trial preceded a separate correction
for imminent lethal. With the engine exhausted, the bot can set
Virakam to block an attack while keeping Belle in hand.

### Springans

The planner compares the Field Spell, Ratpier and Tri-Brigade lines
against conserving materials. Tally-ho checks which costs the server
still permits after chaining, including the one- and two-detach cases.
The second trial improved on the first trial's 31 wins but remained
two below the predecessor. Eighteen of 35 reviewed entries passed
with adaptations. Keep the current level and review the weaker matchups.

### DoomZ

The planner compares Pendulum placement, equipped Xyz Monsters and
recovery after a paid cost. Varudras keeps its second material if
the first effect leaves no worthwhile visible threat. The
[ordered cases](../Tools/Executors/DoomZ/openings.json) include
alternative equip choices. Some one-card starts were tested with
reduced hands. The Elara line reached Patron instead of Graflareio.
A shuffled comparison of this revision is still due.

### ClownCrew

The planner compares Ritual costs, searches and draws from the
available Clown Crew pieces. Under a draw lock it can keep live
interruptions instead of duplicate engine cards. In the repeated
[opening](../Tools/Executors/ClownCrew/openings.json), Matinee
supplied Flair and Meteor recovered Malabarisme. The intended board
appeared in all four repeats, up from one. Two separate OldSchool
cases regressed. Shuffled evaluation is still pending.

## Existing bot comparisons in Arena

**27 December 2026** · In the main comparison of ten existing bots, nine revisions won more matches. The baseline won 100 of 176 (56.8%). The revisions won 122 of 176 (69.3%), a gain of 12.5 percentage points. The two 24-match comparisons carry more weight. Results below count best-of-three matches, shown as wins–losses.

| Registration | Before | Revised | Change in wins | vs CyberDragon | vs SacredBeast |
| --- | ---: | ---: | ---: | ---: | ---: |
| `Blue-Eyes_2025` | 9–7 | 13–3 | +4 | 8–0 → 8–0 | 1–7 → 5–3 |
| `ChaosRitual` | 14–2 | 15–1 | +1 | 8–0 → 7–1 | 6–2 → 8–0 |
| `DarkMagician` | 3–13 | 10–6 | +7 | 2–6 → 7–1 | 1–7 → 3–5 |
| `Yummy` | 7–9 | 9–7 | +2 | 6–2 → 8–0 | 1–7 → 1–7 |
| `Pumpking` | 12–12 | 14–10 | +2 | 10–2 → 10–2 | 2–10 → 4–8 |
| `RaiseMoon` | 10–6 | 13–3 | +3 | 7–1 → 8–0 | 3–5 → 5–3 |
| `Odion` | 12–4 | 13–3 | +1 | 8–0 → 7–1 | 4–4 → 6–2 |
| `Exosister` | 8–8 | 11–5 | +3 | 6–2 → 8–0 | 2–6 → 3–5 |
| `Shaddoll_2025` | 13–11 | 11–13 | -2 | 12–0 → 10–2 | 1–11 → 1–11 |
| `Elfnote` | 12–4 | 13–3 | +1 | 8–0 → 8–0 | 4–4 → 5–3 |

Dark Magician gained five wins against Cyber Dragon and two against Sacred Beast. All four extra Blue-Eyes wins came against Sacred Beast. Yummy improved against Cyber Dragon but still won only one match against Sacred Beast. The two fewer Shaddoll wins came against Cyber Dragon. Its low-life Construct recovery was checked separately and never qualified in the final match sample.

### Reading the comparison

Use [Arena Challenge](../../Arena/README.md#experiments-and-results) with the same two opponent binaries and Standard card pool on both sides of the comparison. Freeze the original executable, decks and roster before changing a bot. Test each side against each opponent eight times, or twelve for Pumpking and Shaddoll_2025. Map the baseline `Neko` to `Yummy`. Record wins, losses and disconnects separately, with half the launches in each seat. The bot that launches first can still choose to go second.

The recorded opponents ran the baseline executable (SHA-256 prefix `0154688aa7`). The revised runtime prefixes were `5525c325e9` and `a952b9a95f` for Blue-Eyes_2025, ChaosRitual and DarkMagician, `a952b9a95f` for Yummy and RaiseMoon, `2a4bb4ad42` for Odion and Elfnote, `d491b4f981` for Exosister, `940a0b7370` for Shaddoll_2025 and `f76c71d5a5` for Pumpking. Some deck lists changed alongside the decisions. The shuffles were independent. Small samples against two opponents cannot isolate a single code change or establish overall playing strength.

The first Exosister revision also scored 11–5. In the later sample the bot used ZEUS to clear four opposing cards in one duel and kept Magnifica against a lone threat in another. Both decisions led to wins.

Across 34 challenges, Arena settled all 544 matches without a timeout or disconnect. Completed duel traces independently confirmed 538 scores. Six matches relied on Arena for the final outcome because a trace ended early. The table excludes preliminary runs and superseded revisions. In the first equal-size pass, the aggregate went from 95 to 111 wins in 160 matches. The larger follow-ups replaced the Pumpking and Shaddoll comparisons above, after an interim 17–7 and 16–8 respectively.

### Solo level review

The December review uses provisional Solo groups. These determine the random opponents a player can meet. Raising a level cannot add decisions to an executor.

| Change | Bots | Supporting observations |
| --- | --- | --- |
| LV4 → LV5 | Blue-Eyes 2025, Toon FTK | Blue-Eyes gained four wins against Sacred Beast in the main comparison. A later test was even at 11–5 per version and a separate direct series went 4–2 for the revision. [Toon](#toon) won 43 of 49 historical shuffled duels, including 25 first-turn wins under its custom rules. The Expert menu warns about turn-one wins. |
| LV3 → LV4 | Dark Magician, Odion, Raise Moon, Mikanko | The first three finished 10–6, 13–3 and 13–3 in the comparison above. [Mikanko](#mikanko-executor) won 110 of 150 matches across 30 opponents in its earlier test. |
| LV3 → LV4 | GemKnight, SacredBeastFiendsmith | Each won 5 of 8 matches twice. Their combined records against CyberDragon and SacredBeast were 8–0 and 2–6 for GemKnight, 7–1 and 3–5 for SacredBeastFiendsmith. |

In separate follow-ups, Yummy went from 12–4 to 9–7 against the original opponents. Neither new decision occurred in those matches. Shaddoll_2025 repeated its comparison at 8–6 versus 5–9. Keep both at their current levels. These follow-ups and the later Blue-Eyes results use separate builds or opponent mixes and are excluded from the main table.

For six new decks, each opening test series used four shuffled matches per opponent. Springans, GemKnight and SacredBeastFiendsmith repeated the series on the same binaries. All 72 matches settled and all 172 duels had complete traces. Despite balanced room launch order, these three bots took the first turn in every duel against CyberDragon. Springans finished 9–7 with only two wins against SacredBeast. The first eight matches for Memento, VanquishSoul and CyberDragonFusion ended 3–5, 2–6 and 0–8. Leave those four bots at LV3 until there is stronger evidence across matchups and turn orders.

## Toon

`Deck=Toon` is a `Test` registration for custom or offline rooms using
the supplied three-Table `AI_Toon.ydk`. The [FTK guide](https://www.ygocombo.com/guides/toon-ftk/)
informs its burn planner. When lethal is unavailable it can switch to
battle or control. Build with Visual Studio MSBuild for .NET Framework 4.8.
The isolated smoke runner needs 64-bit Python 3.11+, a compatible Windows
x64 MDPro4 server and its matching Data directory, including `script.zip`
and `locales/en-US/cards.cdb`. From the workspace root, run the following
commands with a fresh output directory and your installed game paths.

```powershell
msbuild WindBot/WindBot.sln /p:Configuration=Debug /p:Platform="Any CPU"
msbuild WindBot/WindBot.sln /p:Configuration=Release /p:Platform="Any CPU"
WindBot/Tools/Executors/Toon/Test-ToonFTK.bat "D:/YourGame/Data/locales/en-US/cards.cdb"
python WindBot/Tools/Executors/Toon/toon_native_smoke.py --server "D:/YourGame/MDPro4_Data/Plugins/x86_64/ygoserver.dll" --data-root "D:/YourGame/Data" --output-dir Artifacts/Toon/validation
```

The limited-Table #320 fixture checks the Bookmark search and saves the
remaining Table. In the three-Table #43 line, the bot saves the World reset
during Magician's search. Tornado, Exciton, S:P and Zeus have separate resource
checks. There are no dedicated Karmael, Ophion or Dark Rebellion routes or
plans for the optional Zeus overlay refill.

<details>
<summary>Toon burn plan, World searches and recovery</summary>

The executor keeps the opening burn plan first. If Ash stops Funny Dark
Rabbit, the next idle menu determines whether Rabbit can still place
Perfect Toon World. With no placement available, the bot can spend a
search spell such as Toon Bookmark to get World and use the extra Normal
Summon on Animimicat. Only a confirmed placement counts toward the loop.

When World is missing, the current summon and activation menu determines
whether Rabbit can place it. The bot tries available burn, revival and
search actions before spending Cat to bring out a fresh Rabbit. That
fallback needs a Rabbit in hand or deck and a World still in the deck.
It can replace a spent Rabbit to keep Cat for the opponent's turn.
Restoring World enables Box and Terror even after the last World search.
A disabled Perfect Toon World no longer counts as a working field. If
the first search was stopped, the next menu determines whether the field
can still find a starter. When it cannot, Eyes and Box can switch to
control. Before committing Cat or Magician to the burn route, the bot
checks for remaining access to spells after exhausting the World searches.
It preserves pending searches and possible recoveries. This check is
conservative and does not prove that the remaining line can win.

If the burn planner predicts only partial damage and its final step is
Table for the first Blue, Toon can take an offered Terror instead when it
can set and support it and battle is unavailable. The rule leaves lethal
lines and the second Blue for fusion intact.
The bot checks the next offer after each resolution. Opposing effects
can still interrupt the recovery.

When the last World is already face up, control checks what Rabbit could
do next before World or Bookmark spends a search. If there is a monster
to tribute, Toon can take Cat first. Rabbit still has value if Box can
recycle World, the extra summon enables Cat or Cannon can finish. Cat
can bring out Blue when Rabbit has no follow-up and Box is unavailable.
With two other materials including Blue, an already used Cat can become
Ultimate before battle if Terror is in hand or recoverable from the
graveyard. The script must still offer the summon and recovery.

</details>

<details>
<summary>Battle damage, Ultimate, Cannon and Link choices</summary>

On battle turns the bot checks whether Ultimate and the remaining
attackers can finish, including an available Cannon line. Outside the burn
route, Toon checks whether an offered deck search can supply the missing
material before taking Rabbit. It rebuilds the recipe at the next actual
summon offer. A recipe that spends Cannon must finish with battle damage
alone. The bot prefers to retain Cannon when another recipe deals enough
battle damage. The battle estimate also pairs non-direct attackers with
weaker face-up attack-position monsters, using each target once and
applying the usual battle safety checks. This greedy estimate excludes
Blue from attacks over blockers, ignores piercing and does not anticipate
responses. Battle selection checks the board again before targeting.

The 16:04 observed-state fixture checks a second Blue from World, keeping
Cannon through the fusion, Ultimate attacking directly for 4500 and Dark
Magician of Destruction attacking Cross-Sheep for 2100. Cannon needs an
actual Main Phase 2 summon offer and three bodies including itself to
cover the remaining 1400 LP. The fixture checks that decision. The native
suite does not reproduce this particular board.

A newly summoned Blue-Eyes Toon Dragon contributes no attack damage that turn, even with
Ultimate on the field. When a fresh Blue, a spent Rabbit and Cat would
otherwise have to fuse together, Table can search a second Blue to keep
Cat. The next idle menu must still offer Ultimate. When a direct attack
or useful battle is unavailable, Toon can make a Link before battle.
After checking other actions it can skip battle against known blockers.
Debug logs list the attackers passed to Toon when the battle AI receives
a nonempty attacker list. It checks LP and the actual summon offers again in
Main Phase 2. Control can spend Rabbit while retaining Cat, recover Eyes
for Mind Scan, or set a drawn Mind Scan. I:P can turn spare monsters into
S:P on the opposing turn. If World is lost, I:P can use an unused Cat
as material for S:P.
Without that play, Cat can escape targeting by tributing itself for Blue
when offered. Dharc requires a visible DARK revival prospect.
Ultimate can dodge successive attacks even when the server asks a generic
yes/no question on the second attack. That fallback requires an opposing
battle phase and a face-up Toon defender. These local decisions cannot
predict future responses or guarantee the projected damage.

</details>

<details>
<summary>Mind Scan, negation timing and responses to removal</summary>

Mind Scan ranks revealed hand cards, face-up effect monsters and
face-up continuous, field and equip cards by turn, phase and resources.
It can preempt repeatable removal or a search before the opponent's Main
Phase. The checks distinguish activation-only searches, some equip and
monster requirements, and hand-only discard effects. Mind Scan can cover
an opening spell during the opponent's Standby Phase. It skips names
already on the chain and tracks
some once-per-turn uses separately from other effects on the same card.
If Cat can tribute the lone opposing starter, Mind can cover another name.
Debug logs show the priority and the subsequent legal declaration.

Use the English card database for effect recognition. Toon looks for
wording that indicates searches, removal, Fusion Summons and quick
negates. It checks some costs such as Xyz materials. It also keeps
explicit rules for familiar hand traps and the bot's own cards. These
estimates can miss alternate wording, conditions or modes. Unrecognized
text alone does not trigger a Mind Scan declaration. The opposing deck
name and unknown hand identities play no part in these choices.

On the first turn, Toon can hold Ash against an opening search when the
opponent has several cards left and Toon has Impermanence. It considers
whether spending a monster would strand One for One. Against a search
on summon it can prefer an offered negate over Ghost Ogre because
destroying the source may still let the opponent search.

On its own turn Toon can save World's dodge against a targeted return
of Rabbit. It tracks Rabbit's extra Normal Summon and looks for a visible
targeted negate or a way to summon Cat with One for One. The next legal
menu determines whether it can replay Rabbit or use the backup. The
16:52 position with Dramatic Rescue and Swordmaster and a second version
with Compulsory Evacuation Device and Chixiao are executor fixtures.
These checks cover the decisions before and after the return. The native
games below do not recreate either chain.

The declaration takes effect only after that copy resolves successfully.
A higher chain link can still require a response. While the same Mind
Scan remains active this turn, Toon saves Terror and Ash against the
covered name, and saves Impermanence when it would target that name.
Other chain links and different targets remain eligible. The declaration
also affects our own cards. Cat can chain above a pending declaration,
but Toon skips the matching activation after resolution. Removing or
setting Mind Scan clears the declaration. The bot cannot predict whether
a later chain link will remove protection.

</details>

<details>
<summary>Fixed native openings and the decisions they verify</summary>

The native runner uses isolated no-shuffle, no-deck-check games, alternating
the requested seats in each pair. The single fresh-Blue game uses reduced
decks padded to 40 cards with Blue-Eyes White Dragons. The opponent
summons a single Rabbit. On turn two Cat trades it for Blue. The runner
checks that Table finds the second Blue, Ultimate uses both Blues plus
Rabbit and deals 4500 while Cat remains. This isolates the play from the
12:31 duel. The observed-state checks include that duel's three blockers.

The first pair recreates the 09:53
opening of December 19. Both Toon clients start with Rabbit, Bookmark,
Animimicat, Ash and Terror in different orders. The runner checks the first
player's log for Ash stopping Rabbit, Bookmark finding World, Cat entering
play, Rabbit returning and activating again, and lethal damage before the
next Draw Phase. The opponent is another Toon client with the same build.

The second pair uses the 10:05 opening of Table, Animimicat, Ash,
Blue-Eyes Toon Dragon and Evil Box against a fixed Toon opponent holding
Ghost Ogre, Rabbit, Animimicat, Terror and Bookmark. Only the game where
Table goes first reproduces the interruption. The runner checks that
Ogre removes World, Cat brings out Rabbit, World returns and Dark-Eyes
restores Cat. It then checks Box and Terror, the three responses on turn
two and Ultimate's finishing attack on turn three. The opposing hand and
subsequent draws are fixture choices. This recreates the decision point
without replaying the entire live duel.

The Rabbit and December 19 replay openings
face a passive deck of Blue-Eyes White Dragons. The replay case reproduces
the opening hand only. The pressure and control decks replace Warlock with
a vanilla monster, and the Link opponent also replaces Box. Those changes
exist only in generated fixtures. The runner checks that Mind Scan names
Table in Standby in one game and opposing Cat in the other. Our Cat
removes Rabbit in both. In the second game it verifies the held negates
and a later Terror response.

The last-World game uses a single World, a Blue and Terror in hand
against one opposing Rabbit. The runner checks that World searches Cat,
Cat tributes Rabbit and summons a second Blue, Ultimate attacks directly
for 4500 and Terror is set. In the observed 14:46 Bookmark position,
the first Blue and Terror were in the graveyard. The executor checks
cover the choice of Cat, the tribute of Georgius, the three materials
and the recovery of Terror. They assume no further interruption.

The Cannon pair uses a reduced deck against the passive opponent. The
first player starts with Cannon, two Blues, Toon Dark Magician and World.
The runner checks that World retrieves a Blue on turn three, Cannon goes
back to the deck as material, and both Ultimates attack directly for the
win. The December 19 live position at 14:21 had an Ultimate in the graveyard
and three opposing monsters. That specific search and fusion, the repeat
dodge and the Swordmaster decisions are observed-state checks only.

The last pair uses the original deck order
against the replay opening. Check each `result.json` for completion and
input hashes, then inspect the client logs for turn order and actual plays.
The core RNG seed is unknown.

</details>

<details>
<summary>December 19 checks and shuffled Toon results</summary>

On 2026-12-19 Debug and Release built successfully. Both builds
passed 169/169 observed-state checks. All seventeen Debug games completed
without forced cleanup, with twelve wins and five losses for the tested
seat. In the last-World game, build 378bd8da searched Rabbit, traded it
in battle and lost. The new build searched Cat and won on turn four.
In the Cannon opening going first, the pre-Cannon build dealt 5600
on turn three and won on turn five. The updated bot won on turn three
with two Ultimate attacks. In the reduced fresh-Blue game the prior bot dealt
1100 with Rabbit on turn two. The updated bot dealt 4500 with Ultimate
and kept Cat. Both Ash openings recovered through Bookmark
and dealt 8000 on turn one. With Table going first against Ogre, the prior
build passed with Cat alone and lost. The updated bot ended with World,
Rabbit, Cat, Box and set Terror, held Ash, then won on turn three with
Ultimate. With seats reversed the Ogre hand won by turn-one burn.
Against the passive opponent each of the two
openings burned 8000 on turn one going first and on turn two going second.
The pressure case won after converting a spent Rabbit into Ultimate.
Control split its two games against Link. In the first game, Link used
Mind Scan for Table and Cat for Rabbit. In the reverse opening Control
named opposing Cat and tributed Rabbit. The previous build spent Terror
on the already covered Cat. The updated build kept Terror and Ash, then
used Terror against the opponent's Mind Scan on turn three.
The original order lost twice against the replay opening. I:P into S:P,
Dharc and Formation protection were checked with observed-state fixtures
only in this run. These fixed games do not measure
competitive strength.

A separate shuffled run on December 19 used the same Toon executor on
the development branch before integration with upstream. It used the
same server and English database, with deck checks off and normal
rock-paper-scissors decisions.
It used one game per LV3, LV4 and LV5 entry in `BotWrapper/bot.conf`,
including the Toon mirror. The runner was a local copy of
`SKYNET/Tools/Skynet/native_smoke.py` with the server arguments
`0 0 0 0 5 T F 8000 5 1 0 0`, `noShuffle` set to false and `Hand=0`.
The fixed runner above still uses its original no-shuffle settings.
The final Debug build won 14/14, 25/31 and 4/4 respectively. It won
34/35 going first with 25 turn-one wins, and 9/14 going second.
Opening hands and turn order differed across builds. A single game
per matchup cannot establish an improvement in win rate.

In the Archfiend game, Toon switched to control after Ash stopped World.
Against Rank 8 it abandoned burn and used Mind Scan on a face-up field
spell. It lost both games. The precise last-Table choice, replacement of
a disabled World, equip removal and I:P with an unused Cat after losing
World were checked with executor fixtures. These checks verify choices
on supplied menus and do not predict the rest of a duel.

</details>

## Rush Duel

The MDPro4 roster has eight Rush registrations. Pass the exact name to `--deck`. Each loads its matching `WindBot/Decks/AI_<registration>.ydk` file.

| MDPro4 roster group | WindBot registrations |
| --- | --- |
| `AI_RD1` | `RushDragonDragears` |
| `AI_RD2` | `BusterBlader`, `DinocarriageDynarmix`, `Mituzi`, `SaikyoBattleFlag`, `TheLegend` |
| `AI_RD3` | `Excutie`, `ObsidianMagical` |

Build WindBot and run the offline checks for all eight decks together. The suite loads every listed card, exercises the effect callbacks and records allocated bytes over 12,000 prompts per deck. It also checks that completed duel objects can be collected and that a failed launch releases the client. A local loopback socket on an automatically assigned port verifies the response bytes for mandatory undo, finish and cancel prompts. No duel server is required.

```powershell
python WindBot/Tools/bot_tool.py build --configuration Release
python WindBot/Tools/bot_tool.py check --suite rush --configuration Release --database DeckWorkshop/Data/rush/cards.cdb --deck-dir WindBot/Decks --output Artifacts/WindBot/rush-check
```

Open `Artifacts/WindBot/rush-check/report.json` for the per-deck results and the hashes of the executable and card database. To compare builds, repeat the check with `--bot-exe` pointing at a frozen executable and a fresh output directory. The allocation measurement covers the WindBot thread answering the prompts.

To play, open a room on a compatible host configured with **Rush rules, cards and scripts**. Substitute its address and port in this example.

```powershell
python WindBot/Tools/bot_tool.py run --configuration Release --database DeckWorkshop/Data/rush/cards.cdb --deck SaikyoBattleFlag --host 127.0.0.1 --port 7911
```

<details>
<summary>November memory and rematch checks</summary>

**November 2026 memory check.** Four failed deck launches left four room connections open in the original build. The fix rejected all four before connecting. Across 12,000 synthetic prompts per deck, Release allocations fell from 866 bytes per prompt for Mituzi and 1,004 for the other decks to 134 for all eight. Both builds released all tracked executors, duels and AI instances after 32 simulated duel lifetimes per deck.

The repaired Debug build finished 24 duels on a native MDPro4 Rush host, eight with fixed deck order and 16 shuffled. Every deck played first and second. Both clients recorded all 24 endings, and each batch finished with zero established room connections. During the 16 shuffled games the persistent WindBot worker used 39.44–39.93 MB of private memory after games.

MDPro4's Solo launcher can run its own embedded WindBot on a thread inside the game. That copy needs the fixes integrated into the game build. The measurements above cover this repository's standalone WindBot. For a report from Solo play, record the MDPro4 version, deck, process memory before and after each rematch, and whether a launch failed.

</details>

## Executor origins

These imports use the English `Universal.EN` dialog. Dark Magician the Dragon Knight takes its name from card `41721210`. The deck runs three copies and the executor lists it first among its usual Fusion targets. The import receipt uses its upstream name, Sirokami Dark Magician.

| Roster name | `Deck=` | Source |
| --- | --- | --- |
| Dark Magician the Dragon Knight | `DarkMagicianTheDragonKnight` | [PR #296](https://github.com/IceYGO/windbot/pull/296), first imported at `12d5270`, reconciled at `a3f0d72` |
| Raise Moon | `RaiseMoon` | [PR #297](https://github.com/IceYGO/windbot/pull/297), pinned `12a1d1b` |
| Metalmorph | `Metalmorph` | Supplied personal source and deck |
| Odion | `Odion` | Supplied personal source and deck |
| Bakura - Destiny Board | `DestinyBoard` | Workspace implementation with unrestricted rules and released Necrofear |

For Solo random draft, Bakura and Dragon Knight start at `AI_LV2`. Bakura won four of its 80 recorded final-version matches. Dragon Knight has a recorded completion against OldSchool and limited matchup evidence. Metalmorph and Odion originally started at `AI_LV3` based on their mixed results against RDA and Swordsoul. Odion moved to `AI_LV4` in the [Solo review](#solo-level-review). These are provisional menu tiers. [Recorded match comparisons](#recorded-validation-and-arena-results)

The pinned upstream revisions were unreviewed at import. The
[upstream receipt](../executor-provenance.json) records exact revisions, script
evidence, local compatibility changes and focused checks. The
[personal-executor receipt](../personal-executor-provenance.json) records the supplied
files and fixes. Metalmorph's obsolete `100256007` and Odion's `100257013` were
mapped to released cards `76636978` and `27118421`, respectively, using the selected
database and matching Lua scripts. Odion now uses the Overframe printing `27118422` in the YDK. The decision still matches `27118421`.

The personal executors have a follow-up script and callback audit described below.
Coverage is limited to the recorded scenarios.

**Dragon Knight on 27 December 2026.** The original 40/11 receipt describes the early PR. The merged deck has 40 Main and 15 Extra Deck cards. The executor now calls `PickLine` each turn. The [import receipt](../executor-provenance.json) includes subsequent corrections from `84e33f8`, `c11d08b`, `d0b214f` and `4440504`. Keep using `Deck=DarkMagicianTheDragonKnight` for this deck.

RaiseMoon's optional lexical script helper accepts `SHENGYUE_SCRIPT_DIR` or a
runtime-local `script/` directory, with bounded reads; it does not inspect an
engine's private state or extract `script.zip`. Its guesses are not rule simulation.

## The Crimson King

The live RDA planner now shares one monotonic deadline across background queueing,
search-slot wait, route search and post-processing. Cancellation retires waiting
work, and concurrency/node/candidate caps bound resource use. Three fixed model
hands (Soul, Bone, and Power Vice + Darkness) retain the baseline's exact final
boards, scores and step counts. This establishes those model regressions, not
full rules correctness or a higher win rate.

The import receipts retain their original compatibility checks and native pilots.
Those pilots establish completion for the recorded binaries, not current
competitive strength. Run the checks and compare frozen builds after each
behavior change.

Build Release and run the [RDA planner checks](../Tools/Executors/TheCrimsonKing/Invoke-RdaPlannerChecks.ps1) from the workspace root.

```powershell
.\WindBot\Tools\Executors\TheCrimsonKing\Invoke-RdaPlannerChecks.ps1 `
  -BotExecutable WindBot/bin/Release/WindBot.exe `
  -Database 'DeckWorkshop/Data/standard/cards.cdb' `
  -Deck WindBot/Decks/AI_TheCrimsonKing.ydk `
  -OutputDirectory Artifacts/TheCrimsonKing/planner
```

Use a new output directory for each receipt. Combo fixtures exercise specific
hands, expected actions, interruptions and resets. Native fixtures then verify
actual script prompts. [Arena](../../Arena/README.md) compares preserved baseline and
candidate binaries across opponents; its current UI does not inject hands or
assert combo milestones. Keep match results separate from fixed-hand model tests.
RDA has its own local opponent memory. For a fixed-opponent benchmark, create an
empty `WindBot_knowledge/TheCrimsonKing_knowledge.json.off` file beside **each
participating executable** before launching any clients. This existing marker
disables both collection and memory-based decisions. Verify the trace reports
`memory: disabled, deciding without it`; a frozen executable alone does not freeze
RDA's policy when its memory file keeps changing. Keep normal play's memory
settings separate from these isolated benchmark runtimes.

Use a **Debug** normal WindBot build with the [native verifier](../../SKYNET/Tools/Skynet/native_smoke.py).
The original client's start/result markers are compiled out in Release, so a
Release duel cannot satisfy that tool's completion assertions. Arena uses the
server's ranking API and can compare Release binaries.

## Personal executor checks

Metalmorph retains its supplied deck list, registration and strategic priorities.
Its maintained checks exercise real WindBot dispatch and selection callbacks
against the selected card database. **Odion's November candidate** passed 16
focused checks but scored worse in Arena and was rejected. The source, patch, harness and receipts are in the local
`Artifacts/WindBot/Archive/executor-review-20261102/rejected-odion/` folder.
See the [later comparison](#existing-bot-comparisons-in-arena) for the December revision.

Metal Illusionist distinguishes its summon tutor from its race
change, Flame uses the actual replacement prompt, and Time Engine answers its
resolution benefits without re-running activation logic. Fullmetal chooses burn
damage using original ATK. Max/Flame, Phoenix and Accesscode selections follow
the scripts' actual cost/target/resolution prompts without duplicate queues.
Callback identity comes from accepted actions or immutable chain snapshots.

```powershell
.\WindBot\Tools\Executors\Metalmorph\Invoke-MetalmorphChecks.ps1 `
  -BotExecutable WindBot/bin/Debug/WindBot.exe `
  -Database 'DeckWorkshop/Data/standard/cards.cdb' `
  -Deck WindBot/Decks/AI_Metalmorph.ydk `
  -OutputDirectory Artifacts/Metalmorph/callbacks
```

Use fresh output directories. These synthetic checks establish dispatch, prompts
and state behavior; real Lua-backed duels and Arena results are separate evidence.
The [personal-executor receipt](../personal-executor-provenance.json) retains source
origins, exact script hashes and before/after validation.

## Witchcraft 2026 executor

`Deck=Witchcraft2026` uses a normal registration eligible for random selection and loads
`Decks/AI_Witchcraft2026.ydk` (40 Main / 15 Extra / 7 Side). The original
`Witchcraft` executor/deck remain unchanged. Imported from the selected deck and
implementation at `DaruKani/SKYNET` revision `94a977b2`; no external game files
or databases are bundled by this addition.

The RDA-style planner separates observations, resource-checked predictions and
actual engine offers. It compares guide routes, alternatives and stopping, then
commits one action and replans. Limits are 180 ms, depth 30, beam 64, 5,000 nodes
and 256 candidates per expansion. The guide uses Walpurgis, the low-Witch ladder,
Marka/Dragoon, Terracottan/Pupils/Rilliona, Vice and Edel revival. Fieldless
Lacrima/Maid access and interrupted-route recovery are modeled separately.

<details>
<summary>Witchcraft routes, graveyard choices and opponent responses</summary>

The 2026-12-19 integration brings the Witchcraft changes from `2bd701ab`,
`3f864d92`, `9d501955` and `8882f526` into the single-file executor on
`af05bf32`. It retains the upstream Celebration pair scan and its tie,
single-choice and cancellation behavior. Maid Genni can move the exact
threatened Spellcaster out of the way of an offered targeted interruption,
including Veiler or Imperm on Terracottan during the bot's Main Phase.
The planner accounts for selected face-up summon and activation restrictions
and checks resources before crediting a usable negate under draw pressure.

After Maxx "C" or Fuwalos resolves, the planner tracks successful summon
groups across replans. Fuwalos counts groups involving Deck or Extra Deck
summons. Rilliona can choose a hand-only group. Visible lethal pressure can
justify one base draw penalty for a defensive upgrade. Further draws remain
increasingly expensive. This estimate uses visible ATK and cannot guarantee survival.

The executor's `OpponentAwareness` helper records reviewed public effects and observed usage;
unknown identities, costs and outcomes remain uncertain. Chain forecasts separate
removal from negation, preserve paid costs and reselect actual resolution targets.
They are bounded predictions, not a full opponent simulator or win probabilities.

GY handling covers the 15 applicable identities in this selected list: Seed,
Pittore, Potterie, Schmietta, Genni, Marka, Distortion, Madame Rilliona,
Despian Luluwalilith, Creation, Unveiling, Bystreet, Confusion, Celebration and
Side-deck Draping. Seed returns an exact Spell-containing hand subset and stops
prediction at the unknown draw; Pittore chooses from the actual post-draw hand.
Potterie checks the empty hand; Distortion tracks GY age and discards at resolution.
Genni supports copied Fusion/destruction, recruit/send, Unveiling and bounce,
sharing its copy limit and paying banishes before selecting materials.
Marka/Rilliona/Luluwalilith use real engine-offered triggers. Luluwalilith has
**no qualifying recruit in the current Main Deck**; its native fixture uses
Effect Veiler only as a test input. Lacrima has no own GY activation.

The planner checks the opponent's face-up Dragunity Lord - Georgius and its
actual face-up Dragunity Equip cards on each observation. While the lock is
active, it excludes monster activations in the GY from every projected step.
GY Spells, Traps and material use remain available. Debug logs show
`gy-monster-lock` with the source and Equip slots. A later Luin re-equip
is handled when observed. The planner does not predict that optional chain.
For Genni copying Celebration, a mode must be available without Genni at
activation. Genni can then be selected as banished material after paying cost.

The review of the 11:08:02 duel on 2026-12-19 added four decision checks.

- Vice-Madame considers destruction and recruitment on either turn, with a
  reservation for unresolved summons such as Edel reviving Dragoon.
- Celebration can be Set for the opposing turn. The planner discounts its
  interruptible End Phase return, shares discard resources between Verre and
  Haine and compares the Set with drawing, fusing and stopping. Once Set,
  it compares paired destruction, Fusion and passing on an actual offer.
- Marka ranks the offered tribute choices again at resolution. Public usage
  of the Amazoness Spellcaster search and Fusion are tracked separately, along
  with Fighter and Harpie Lady triggers. The tribute scores appear in the log.
- The Main Phase compares I:P, S:P, Cross-Sheep, Selene and additional DARK
  materials for Dark Magician of Destruction. Link routes start at the current
  offer and replan after summoning. The audit lists `modeled-special` IDs.
  Material and arrow predictions are bounded and the engine controls selection.

</details>

Known limits: heuristic draw valuation, finite action coverage, partial public
effect profiles, aggregated same-name model resources, no automatic side decking,
and no guarantee of a globally optimal line. Pittore deliberately passes with a
nonempty all-non-Witch hand. Draping copy evaluates one useful public S/T target.
Unmodeled Link/Synchro routes and hidden opponent responses are not invented.

Run these commands from the workspace root. The first joins a compatible room
already listening on the specified host and port.

```powershell
WindBot\Tools\Executors\Witchcraft2026\Run-Witchcraft2026.bat 127.0.0.1 7911 "DeckWorkshop\Data\standard\cards.cdb"
WindBot\Tools\Executors\Witchcraft2026\Run-Witchcraft2026.bat --build-only
./WindBot/Tools/Executors/Witchcraft2026/Invoke-Witchcraft2026PlannerChecks.ps1 -BotExecutable WindBot/bin/Debug/WindBot.exe -Database DeckWorkshop/Data/standard/cards.cdb -OutputDirectory Artifacts/Witchcraft2026/review/planner
./WindBot/Tools/Executors/Witchcraft2026/Invoke-WitchcraftOpponentChecks.ps1 -BotExecutable WindBot/bin/Debug/WindBot.exe -Database DeckWorkshop/Data/standard/cards.cdb -OutputDirectory Artifacts/Witchcraft2026/review/opponent
./WindBot/Tools/Executors/Witchcraft2026/Invoke-Witchcraft2026NativeChecks.ps1 -BotExecutable WindBot/bin/Debug/WindBot.exe -Python python -ServerLibrary D:/YourGame/MDPro4_Data/Plugins/x86_64/ygoserver.dll -DataRoot D:/YourGame/Data -OutputDirectory Artifacts/Witchcraft2026/review/guide -AllowVerifiedLethal
./WindBot/Tools/Executors/Witchcraft2026/Invoke-Witchcraft2026NativeChecks.ps1 -BotExecutable WindBot/bin/Debug/WindBot.exe -Python python -ServerLibrary D:/YourGame/MDPro4_Data/Plugins/x86_64/ygoserver.dll -DataRoot D:/YourGame/Data -OutputDirectory Artifacts/Witchcraft2026/review/pittore -Scenario Pittore
python WindBot/Tools/Executors/Witchcraft2026/witchcraft_grave_native.py --scenario seed --core D:/YourGame/MDPro4_Data/Plugins/x86_64/ocgcore.dll --database D:/YourGame/Data/locales/en-US/cards.cdb --scripts D:/YourGame/Data/script.zip --output Artifacts/Witchcraft2026/review/seed.json
foreach ($case in 'georgius-equipped','georgius-bare','genni-celebration-short','genni-celebration','verre-bystreet','verre-hand','verre-walpurgis','haine-bystreet','haine-hand','haine-walpurgis') {
    python -B WindBot/Tools/Executors/Witchcraft2026/witchcraft_grave_native.py --scenario $case --core D:/YourGame/MDPro4_Data/Plugins/x86_64/ocgcore.dll --database D:/YourGame/Data/locales/en-US/cards.cdb --scripts D:/YourGame/Data/script.zip --output "Artifacts/Witchcraft2026/review/$case.json"
}
```

Use fresh receipt paths, Python 3.11+ and the installed scripts and CDB selected
for the native host. Both 2026 Windows launchers build Debug, accept a CDB as
their third argument and a room password as their fourth. With the CDB omitted
they use the bundled `DeckWorkshop/Data/standard/cards.cdb`. Each launch writes a
decision log at `Artifacts/<Deck>/run-<stamp>/decisions.log`.

<details>
<summary>Verre and Haine cost checks on December 19</summary>

The 13:37:58 review on 2026-12-19 covers Verre and Haine costs. On our turn,
active Walpurgis enables a Witchcrafter Spell or Trap from the Deck other
than Walpurgis. Otherwise the bot prefers a Spell in hand to preserve
Bystreet's protection, unless the opponent targets Bystreet. A face-up
Bystreet can pay even with no Spell in hand. Field payment and End Phase
recovery share a turn limit. The engine's cost list controls the final choice.
The opponent suite reconstructs the Amazoness Fusion decision separately
from the complete duel.

Debug and Release each passed 239/239 opponent and 111/111 planner checks.
The previous build missed nine opponent checks and one planner check.
Debug passed 14/14 RDA checks. Six installed-core cost scenarios passed
12 assertions. Against passive Default, four fixed hands won with 14/14
Pittore and 39/44 strict guide assertions. Duel 1 of Guide finished by
verified lethal before the last five steps. Two fixed openings with the
registered deck's multiset also won against TheCrimsonKing.

</details>

<details>
<summary>Reproduce the two synthetic field-payment probes</summary>

To isolate field payments in a full client, run the following from the
workspace root with the same installed host, Python and Debug build.
These synthetic decks use the host's no-deck-check mode. Each contains
Maid Genni, Bystreet, 37 inert Battle Ox copies and one boss. Both probes
lost to TheCrimsonKing but recorded the expected backrow payment. They
test callbacks and do not estimate win rates. Opponent actions may vary.

```powershell
New-Item -ItemType Directory -Force -Path Artifacts/Witchcraft2026/review | Out-Null
foreach ($boss in '21522601','84523092') {
    $fixture = "Artifacts/Witchcraft2026/review/$boss.ydk"
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($fixture), (@('#main','7656689','83289866') + @('5053103') * 37 + @($boss,'#extra','!side')), [Text.UTF8Encoding]::new($false))
    python -B SKYNET/Tools/Skynet/native_smoke.py --server D:/YourGame/MDPro4_Data/Plugins/x86_64/ygoserver.dll --data-root D:/YourGame/Data --bot-exe WindBot/bin/Debug/WindBot.exe --policy Witchcraft2026 --opponent-policy TheCrimsonKing --deck $fixture --opponent-deck WindBot/Decks/AI_TheCrimsonKing.ydk --games 1 --timeout 65 --output-dir "Artifacts/Witchcraft2026/review/boss-$boss"
    Select-String -Path "Artifacts/Witchcraft2026/review/boss-$boss/duel-01/client-0.log" -Pattern "payment: source=$boss card=83289866 zone=Backrow","Bystreet from SpellZone move to Grave"
}
```

</details>

<details>
<summary>Earlier Witchcraft checks and their limits</summary>

The 13:25:03 review on 2026-12-19 protects Madame Verre and Pupils in face-up
defence unless their damage is needed for an open-field finish in Main Phase 1.
Before entering Battle, the executor considers face-up monsters the engine
offers for repositioning, including Vice-Madame. It changes one position
and recalculates. The estimate excludes optional boosts and assumes the
current attackers can attack. Battle prompts determine actual attacks.
The old log lacks the complete reposition offer, so the opponent checks
exercise the finish both with and without Vice available. An idle Link summon
is checked at completion before a subsequent trigger can add further monsters.

Debug and Release passed 195/195 opponent and 106/106 planner checks with
the installed English CDB. The previous build at `e9e74995` missed 23 of
the 195 opponent checks. Debug passed 14/14 RDA checks. Four fixed-hand games
against passive Default ended in wins. Pittore passed 14/14 assertions and
recorded Vice changing to attack and attacking directly. Guide passed 39/44
strict assertions with a separately verified early lethal in duel 1.

For the 11:08:02 update on 2026-12-19, Debug and Release each passed 106/106
planner and 160/160 opponent/GY checks against the installed MDPro4 English CDB.
The reconstructed post-Purge idle prompt selected Set Celebration in GameAI.
The Marka test separately reconstructed the public chain and release choices.
Debug passed 14/14 RDA checks. Against passive Default the two Pittore duels
passed 14/14 checks, including the five-card start and the sixth-card Creation
route. The two guide duels passed 42/44 strict checks. Duel 1 finished by
verified lethal before recovering and setting Distortion. All four games ended
in wins. These fixed hands do not replay the Amazoness opponent or establish
competitive results. Planner search timing can vary the route.

On 2026-12-19, the Georgius update passed 106/106 planner and 134/134
opponent/GY checks for both Debug and Release with the installed MDPro4 English
CDB (use `D:/YourGame/Data/locales/en-US/cards.cdb` for `-Database`). The
same opponent/GY suite failed 11 checks on `52f811e4`. The turn-three
fixture reconstructs the relevant public Equip and Witchcrafter resources
from session 101256. It does not replay the whole duel. The installed core
passed 50 assertions in 24 grave scenarios. Debug passed 14/14 RDA checks.
Two fixed-opening Debug duels against passive Default using the installed
host passed 44/44 strict guide milestones. These runs did not measure Arena strength.

Upstream-based branch validation (2026-11-15): Debug/Release builds; 90/90 planner,
119/119 opponent/GY and 14/14 RDA regression assertions. Full-bot guide: two
completed wins against passive Default, **39/44 strict milestones**, with a
separately verified early lethal in duel 1. Strict misses are retained, not
renamed passes. The earlier source-runtime run reached 44/44; bounded scheduling
can select a shorter win. Native GY fixture drivers pass 43/43 assertions across
21 scenarios, verifying mechanics separately from executor strategy. No Arena
strength comparison is claimed.

</details>

## Voiceless Voice routes and recovery

`Deck=Voiceless` loads `Decks/AI_Voiceless.ydk`. Its 40-card main deck includes
Blessing; the nine-card Extra Deck includes Linkuriboh and Secure Gardna. The executor uses the RDA structure of
observed state, isolated card transitions, bounded search and actual-offer
execution. It does not run Lua inside its planner or share SKYNET training state.

The five supplied routes are implemented with these minimum starters (assuming
the required remaining deck/Extra Deck cards and no initial restrictions):

| Starter | Own-turn route | Opponent-turn follow-up |
| --- | --- | --- |
| Lo | Barrier, Saffira, Skull Guardian, then Dyna Mondo | Revive Skull, revive Lo and place Radiance. |
| Diviner | Send Trias, Tribute Diviner, recruit Lo, then the Dyna route | Revive Skull/Lo and place Radiance. |
| Lo plus an extra Spell | Establish Skull, Link Lo into Linkuriboh, summon Dragon Sage | Respond with Sage to summon Sauravis, revive Lo and place Radiance. |
| Pre-Preparation plus a suitable Level 7+ LIGHT tribute | Prayers summons Skull; find Lo, Barrier and Dragon Sage | Sage supplies the second Ritual, Lo and Radiance. |
| Lo plus Skull Guardian | Barrier finds Blessing; Linkuriboh sends Lo to GY; Blessing recovers Lo; Secure Gardna triggers the Ritual Summon | Blessing responds to a non-Ritual summon with Sauravis; Lo returns and places Radiance. |

Blessing does not perform Link Summons itself. Opponent-turn effects are
conditional opportunities, not disruption already available at the end of our
turn. The planner compares current protection with those opportunities and
replans from actual card locations, negation, effect usage and observed search
locks. It supports alternatives after interruptions instead of advancing an
unchecked fixed combo counter. Search is synchronous, capped at 100 ms, 2,048
expanded states, beam width 128 and depth 24, with cancellation and a bounded
per-duel cache. This is a model of the supported routes, not a complete duel
simulator or an arbitrary ritual-material solver; the server still owns legality.

Location/effect-specific handlers and script-stage selection callbacks cover Lo,
Barrier, Saffira, Skull Guardian, Prayers, Diviner/Trias, Blessing, Dragon Sage,
Sauravis, Radiance and the three Link routes. Single optional triggers with an
unknown description use observed summon context. Selection and effect-use state
reset at their actual chain/phase/turn boundaries. Existing names remain. Voiceless now uses the default `Normal` registration and
can enter the normal random-deck pool. The measured scenarios do not imply
exhaustive card, matchup or tag-duel coverage.

Run focused dispatcher/prompt checks from the workspace root:

```powershell
.\WindBot\Tools\Executors\Voiceless\Invoke-VoicelessChecks.ps1 `
  -BotExecutable WindBot/bin/Debug/WindBot.exe `
  -Database 'DeckWorkshop/Data/standard/cards.cdb' `
  -Deck WindBot/Decks/AI_Voiceless.ydk `
  -OutputDirectory Artifacts/Voiceless/focused
```

Run the five real-engine routes, Ash/Droll recovery, Veiler protection and a
resolved-Veiler recovery on the next own turn (nine scenarios):

```powershell
python WindBot/Tools/Executors/Voiceless/voiceless_native_checks.py `
  --bot-exe WindBot/bin/Debug/WindBot.exe `
  --opponent-exe D:/YourFrozenBot/Debug/WindBot.exe `
  --data-root D:/YourGame/Data `
  --server D:/YourGame/MDPro4_Data/Plugins/x86_64/ygoserver.dll `
  --deck WindBot/Decks/AI_Voiceless.ydk `
  --output-dir Artifacts/Voiceless/native
```

Both commands require fresh output directories. The native runner takes explicit
host/opponent inputs, forces the fixture play order through rock-paper-scissors,
verifies the observed opening hand, and asserts actual moves and board milestones
through the opponent's next turn. The resolved-Veiler case instead checks the
next own turn: its opening has no surviving extender, so recovery uses the
fixture's known Saffira draw rather than inventing a first-turn continuation.
Interruption assertions require an ordered, incomplete-board-to-recovery sequence
and check the stopped search/placement; the separate protection case checks
Skull Guardian answering Veiler. Its no-shuffle/no-deck-check fixtures and
scripted opponent deck lists are correctness tests, not legal-format strength
comparisons. Core RNG is not seeded or claimed reproducible. The supplied native
DLL and frozen baseline are local ignored artifacts; select your own equivalent
paths on another machine. Use a Debug client for its authoritative result logs.

Exact source/script/deck hashes and separate focused, native and Arena evidence
are recorded in [voiceless-provenance.json](../voiceless-provenance.json).

## Sky Striker 2026 executor

`Deck=SkyStriker2026` is a separate normal registration using
`Decks/AI_SkyStriker2026.ydk` (40 Main / 15 Extra / 13 Side). The original
`SkyStriker` executor/deck remain unchanged. Imported from the tested
implementation at `DaruKani/SKYNET` revision `94a977b2`, with a distinct roster
entry. No dependency on the separate Witchcraft executor is required.

The 2026-12-19 list comes from the owner's
`D:/Games/MDPro4/Deck/AI_SkyStriker2026.ydk`. Main, Extra and Side retain
their printed IDs and order. Cosmetic client metadata is omitted. The two
Forbidden Crowns and all three Forbidden Droplets are in the Side. Fixed
opening checks keep the previous 40/15/15 list in the developer tools as
`SkyStriker2026-LegacyFixture.ydk`. The native test wrapper runs that suite
and three openings with the new artwork plus any requested mirror games.

For paired Solo evaluations use only the Main and Extra sections of the
owner's list. Verify their printed IDs against the registered deck before
shuffling and compare both players' actual deck files between builds. The
December 19 input has three 9726841 and two 71599346 in Main and no
98829635. Do not substitute the legacy fixture for this evaluation.

The recovery checks below exercise alternate Linkage against each other
spell in that Main Deck and one outside it. These are synthetic offers.
When the monster field is empty, Linkage can send a disposable own spell
from a pending lower link, even across another player's response. The
selector rechecks the offered copy at resolution. Look for
`Linkage pending source=` in Debug logs and verify the actual graveyard
movement and summon separately. The handler checks card type, visible
state and recognized Lua operations requiring the original spell to stay
on the field. Routine Linkage fuel follows development. Urgent lines can
still set earlier. Unrecognized script dependencies remain possible.

The existing Alter worktree on `codex/sky-board-read` contains the normal
executor, alternate-art list, Fallen and CrossTurn decisions, and script
reader together. Use that worktree root for the commands in this section.
The ordinary executor embeds the frozen CrossTurn round 52 choices
(1,219 exact positions and 132 contexts). It tries an exact key first,
then a context key if absent, and keeps the normal choice when the result
is unavailable. Lab mode `SkyLab=wind26` without `SkyModel=` retains its
empty control. Training histories and installed clients are independent.

The reader inspects Lua text without executing it. Set `MDPRO4_ROOT` to
read `Data/script.zip`, with loose expansion scripts and then YPK files in
reverse filename order taking precedence. A separate
`SKYSTRIKER_SCRIPT_ZIP` overrides the archive. With neither set, the bot
looks beside an explicit `DbPath=` database or above its locale directory.
Set `SKYSTRIKER_LIVE_LUA=0` to disable reading. Missing scripts fall back
to the local handlers. The reader uses public link descriptions, zones
and targets. Shared effects across ambiguous matches can influence a
response. Debug logs compare expected changes with movement during each
resolving link and record observed plays. The planner drops stale plans.
Movement alone cannot prove causality or detect every lock or negation.

For offline checks only, use Python 3.11+, Visual Studio MSBuild, .NET
Framework 4.8, a compatible English database and matching scripts. Use
fresh report names. These commands never launch a duel or write a model.

```powershell
msbuild WindBot/WindBot.sln /p:Configuration=Debug /p:Platform="Any CPU"
$tools = 'WindBot/Tools/Executors/SkyStriker2026'
$logs = 'Artifacts/kb-albaz-elfnote'
$env:MDPRO4_ROOT = (Resolve-Path "$logs/official").Path
& "$tools/Invoke-SkyStrikerRecoveryChecks.ps1" -BotExecutable WindBot/bin/Debug/WindBot.exe -CardDatabase "$env:MDPRO4_ROOT/Data/cards.cdb" -OutputDirectory Artifacts/alter-recovery -LiveLua
& "$tools/Invoke-SkyStrikerPlannerChecks.ps1" -BotExecutable WindBot/bin/Debug/WindBot.exe -CardDatabase "$env:MDPRO4_ROOT/Data/cards.cdb" -OutputDirectory Artifacts/alter-planner
$files = (Get-ChildItem "$logs/fresh52/*-Orcust-v52/duel-01/client-0.log").FullName
python -B "$tools/review_behavior.py" @files --executor WindBot/Game/AI/Decks/SkyStriker2026Executor.cs --out Artifacts/alter-review.json
python -B "$tools/review_live_lua.py" "$logs/link" --out Artifacts/reader-review.json
```

The example paths refer to local, ignored evidence. Substitute the matching
script root, database and completed seat-zero logs on another machine.
`--executor` requires matching non-trial wind26 traces and verifies each
recorded offer against the embedded table. Omit it for ordinary Debug
logs. The separate reader review needs `live result` lines. Keep the two
cohorts separate. Older logs lack some observed plays and forecasts.
Flags point to lines for inspection, and a replayed choice says nothing
about which offers the merged planner will encounter in a future game.

The executor uses the database artwork alias for decisions, effect option
indices, material uniqueness, battle search and learned choices. The physical
cards and server offers keep their original identities. Power of the Duelist
tracks distinct monster Attributes activated on the field or in the GY
during the current turn. The bot conservatively excludes chains marked
negated or disabled and never counts a hand activation or a summon alone.
With enough confirmed Attributes it can banish one monster, draw two and
discard one, or disable two face-up cards. Shizuku's End Phase search is
never credited ahead of time. After higher-priority plays, the bot can
set one copy on turn one or in Main Phase 2, keeping the fifth slot open.
The opponent's turn starts with zero confirmed Attributes. Set Power can
respond to an opponent's chain or act on an open window. It skips the End
Phase and its own chain links.

An uncovered declaration risks losing the board at the End Phase. On its
own turn the bot only risks it for a supported Main Phase 1 lethal after
banishing a specific face-up blocker. During an opponent's attack it can
banish the attacker if projected battle damage is lethal or if Power is
the only card left on its field and damage is positive. New cards placed
on the field before the End Phase can still be lost.

The bounded RDA-style route planner compares executable continuations and retained
resources. Each actual offer, chain outcome and interruption can invalidate the
forecast. Raye/Roze access, Zero setup, Engage/Kagari recovery, Linkage battle
extension, Lemnisgate field/GY conversion, modern Ace links and the
Fallen/Dogma/Ecclesia package have explicit decisions and offered-card callbacks.
Draw/search restrictions and the Main Monster Zone condition constrain planning;
a plan cannot reserve an unavailable search and suppress a real setup action.

Alter binds its ordered executor registrations to each Main Phase packet.
Each conditional branch retains the physical card, effect description and
original handler. GameAI still supplies the actual candidate and response
index. The original handler runs only on dispatch. Reaching a later handler
retires the earlier candidates, including those filtered before dispatch.
The closing set list reserves one spell/trap slot. Battle and End follow
the other actions unless an earlier battle handler already accepted.
Quick windows use their own offers, including at chain depth zero.

The nine Striker Links share material selectors between projection and
execution. The search models Ace rotations, Roze plus an existing Ace into
Zero, recovery and some further searches. The root uses offered copies.
Future steps remain predictions. Other branches, including responses,
TY-PHON, repositioning and conditional effects, run their guards one
action at a time and wait for the next observation. There is no general
simulation of Lua, future draws, opposing responses or every continuation.
An `Unmodeled` line still measures a gap in the multi-step forecast.
Inspect `window=`, `offeredMask=`, `projectedLinks=`, `conditional=`
and the matching `route handler=` trace to distinguish it from a pass.
Shared decision metadata can show the binding delegate. The deck trace
records the original handler name and acceptance, which alone cannot
establish successful resolution.

The recovery checks read the built `Decks/AI_SkyStriker2026.ydk` through
Extra and bind synthetic offers for its 55 physical cards (30 printed
IDs). They also check Link materials, separate effect descriptions,
closing sets and phase exits. These fixtures test dispatch and projection.
Use the original logs only for historical behavior.

Battle planning uses observed attackable targets, spent attackers and current
damage modifiers, with bounded search and replanning after each event. It does
not assume unknown backrow or hand responses are absent. Removal is not treated
as negation; known GY follow-ups and paid costs are accounted for. Lemnisgate
compares conversion/timing value against a free normal Link or immediate battle.
This remains a partial heuristic model, not universal effect coverage or an
optimal-play guarantee. Side-card handlers do not imply automatic side decking.

Run these commands from the workspace root. Only the first needs an open room.

```powershell
WindBot\Tools\Executors\SkyStriker2026\Run-SkyStriker2026.bat 127.0.0.1 7911 "DeckWorkshop\Data\standard\cards.cdb"
WindBot\Tools\Executors\SkyStriker2026\Run-SkyStriker2026.bat --build-only
./WindBot/Tools/Executors/SkyStriker2026/Invoke-SkyStrikerPlannerChecks.ps1 -BotExecutable WindBot/bin/Debug/WindBot.exe -CardDatabase DeckWorkshop/Data/standard/cards.cdb -OutputDirectory Artifacts/SkyStriker2026/review/planner
./WindBot/Tools/Executors/SkyStriker2026/Invoke-SkyStrikerRecoveryChecks.ps1 -BotExecutable WindBot/bin/Debug/WindBot.exe -CardDatabase DeckWorkshop/Data/standard/cards.cdb -OutputDirectory Artifacts/SkyStriker2026/review/recovery
./WindBot/Tools/Executors/SkyStriker2026/Test-SkyStriker2026.ps1 -Python python -DataRoot D:/YourGame/Data -Server D:/YourGame/MDPro4_Data/Plugins/x86_64/ygoserver.dll -OutputDirectory Artifacts/SkyStriker2026/review/native -MirrorGames 2
```

Use fresh receipt paths, Python 3.11+ and explicitly selected compatible CDB,
scripts and duel server. The test wrapper builds Debug/Release, runs focused
checks, recovery fixtures, fixed-opening native scenarios and the requested even
number of mirror games. Its seed controls fixture deck permutations, **not** the
unknown core RNG. Runtime inputs, logs and result receipts stay under ignored
`Artifacts/`; no external scripts or game settings are edited.

The Windows launcher writes `Artifacts/SkyStriker2026/run-<stamp>/decisions.log`.
Omit `-OutputDirectory` on `Test-SkyStriker2026.ps1` for a fresh
`Artifacts/SkyStriker2026/check-<stamp>/` directory.

Upstream-based branch validation (2026-11-15): Debug/Release builds and focused
92/92 planner/policy plus 18/18 recovery assertions. Native scripted recovery
passes 6/6 cases; five fixed-opening scenarios and two paired mirror games pass
their behavior/completion audits (designated client: one win, one loss).
These checks are not a frozen Arena comparison or a competitive-strength claim.
Normal registration is a selection category, not a certification of playing skill.

### Continuous SkyStriker2026 training

The registered `SkyStriker2026` executor now has an opt-in offline trainer.
Both seats use WindBot. The tool reuses the private native room launcher in
`SKYNET/Tools/Skynet/native_smoke.py`. The SKYNET agent and its learning files
are outside this training loop. A normal Solo deployment uses the original
registration, deck, wrapper and dialogs. Each checkpoint includes a complete
`SkyStriker2026Executor.cs` with embedded preferences. It requires no JSON,
model file or Python installation to play after the normal WindBot build.

Use Windows x64, Python 3.11+ with SQLite, .NET Framework 4.8 and Visual
Studio MSBuild. Set the installation path to a matching MDPro4 host,
scripts and English database. Use a local NTFS output volume with ample
space for history, per-round source snapshots and isolated rooms. From
the workspace root in Developer PowerShell run these commands.

```powershell
msbuild WindBot/WindBot.sln /p:Configuration=Debug /p:Platform="Any CPU"
msbuild WindBot/WindBot.sln /p:Configuration=Release /p:Platform="Any CPU"
$env:MDPRO4_ROOT = 'D:\Games\MDPro4'
$tools = 'WindBot/Tools/Executors/SkyStriker2026'
python "$tools/test_sky2026_train.py"
& "$tools/Train-SkyStriker2026.cmd" check
& "$tools/Train-SkyStriker2026.cmd" prepare
& "$tools/Train-SkyStriker2026.cmd" run
```

The default is seven days of elapsed running time across sessions, excluding
time between exits and resumes. The process must be running for duels to
advance. Windows sleep, a native timeout or draining active rooms can affect
effective play time. There is no background service or automatic restart.
The `prepare` action creates a paused session and local shortcuts under
`Artifacts/Sky2026-CrossTurn/` without starting a duel. Open `Dashboard.html`
in that directory for the queue and results. Session fingerprints include
the deck file, engine, data, build, roster levels and reserved opponents.
Editing the registered list requires a new output folder. The earlier
`Artifacts/Sky2026/` and `Artifacts/Sky2026-AltArt/` histories stay separate.
The cross-turn session is independent of the original AltArt and Fallen
histories. For a fresh session use the commands above. To continue from a
paused AltArt or Fallen trainer, replace the prepare command above with
the following before the first run. Use the folder that contains history.db.

```powershell
python "$tools/sky2026_train.py" prepare --inherit ../sky-strategy/Artifacts/Sky2026-AltArt --seed 100260211
& "$tools/Train-SkyStriker2026.cmd" export
```

Import reads the original SQLite file in read-only mode. Deck contents and
order, roster, holdout, server, database and scripts must match. The
selected leader's checked rule table becomes the new build's round zero.
Its choices are the default during exploration. A trial can reverse a
prior choice, and new supported rules take priority on conflicting keys.
The trainer imports seeds of unsolved losses against training opponents
for fresh simulation. It excludes old holdout outcomes, incomplete
branches and old rewards. The dashboard separates the earlier duel count
from new games. The old history has no turn-three choice labels. There is
no conversion of those games into invented opponent-turn examples.
Use a new output directory for each build and a fresh seed range.

Use `Start-or-Resume-7-Days.cmd` in the new folder to resume.

For a shorter session double-click `Run-2-Hours.cmd` in the same folder or
run `& "$tools/Train-SkyStriker2026.cmd" run-2h` from the workspace root.
Each launch allows at most two additional hours of scheduling within the
original seven-day budget. Active rooms finish before pausing. The dashboard
shows the time to automatic pause and the shared total remaining. Use
`Pause.cmd` to stop earlier. Both launchers share the same history.
Use the following commands in a second shell with the same environment.

```powershell
& "$tools/Train-SkyStriker2026.cmd" pause
& "$tools/Train-SkyStriker2026.cmd" status
& "$tools/Train-SkyStriker2026.cmd" run
& "$tools/Train-SkyStriker2026.cmd" export
```

Pause or Ctrl+C stops scheduling and lets active duels finish. Run resumes
the saved plan and remaining budget. SQLite commits completed duels with
unique match IDs and round state. An interrupted, uncommitted duel may be
retried. The trainer stops below 3 GiB free space or after three consecutive
failures for one order, with one narrow exception. During training only,
three identical opponent MSG_RETRY failures on one branch with a clean
Sky client quarantine that seed and branch in `status.json` under
`rejectedBranches`. Other branches remain eligible. At most three branches
can be quarantined per round. An invalid opening contributes no hand.
Target errors, unknown failures and invalid evaluation pairs still stop the
run after three attempts. Failed games supply no reward. For an older
session stopped on an opponent retry such as Ashtra SelectUnselect, run the
existing `Run-2-Hours.cmd` or `Start-or-Resume-7-Days.cmd` in the same folder.
The trainer verifies failures again because older receipts did not record
the cause. No rebuild, new history or checkpoint export is needed.
If an older run stopped
with "Missing turn boundary" when turn three skipped its Draw Phase, use the
same session launcher to retry the uncommitted order. The parser uses the
executor's turn-three snapshot to separate later wins from turn-two OTKs.
Later turn counts are estimates when phases and action traces are absent.
Keep the entire session including history.db and rounds/. Keep builds, decks,
host and data unchanged for the session. A separate folder starts a new
experiment. For a short check use the following command.

```powershell
python "$tools/sky2026_train.py" run --output Artifacts/sky-short --cycles 1 --hands 8 --tests 4 --workers 4
```

The trainer reads `AI_LV1` through `AI_LV5` in `WindBot/BotWrapper/bot.conf`
and resolves each registration to its YDK. It excludes Rush, unnumbered
groups and the target itself. The schedule cycles through levels 1 to 5,
one level per round regardless of score. Each visit resumes the rotation
within that level. Imported sessions begin with LV3, then LV4, LV5, LV1
and LV2. A default round tries 24 new second-player orders, up to six
previously unseen archived losses and up to six unsolved hands from that
level. Archived losses receive up to four fresh alternatives. It tries at most two new
branches on LV1, three on LV2 and four on LV3 to LV5 per fresh order.
Replays try two further branches with a lifetime maximum of twelve
alternatives per hand.

| Solo level | Training opponents | Reserved evaluation opponents | Win target |
| --- | ---: | --- | ---: |
| 1 | 4 | Frog, Horus | 100% |
| 2 | 21 | Dragunity, HeroBeat | 100% |
| 3 | 18 | Orcust, Odion | 75% |
| 4 | 29 | Swordsoul | 50% |
| 5 | 5 | Labrynth, ChaosRitual | 50% |

Matched prefix
comparisons reward a real turn-two kill first, then terminal result, net
pressure, board and resources. A changed parent can earn credit for a
better child. Updating a hand replaces its votes. The table holds 4096
entries including at most 1024 shared choices. Up to 512 shared choices
match an entire context and require three orders with no observed negative
cases. The additional choices below use the remaining shared capacity.

After each training round, including the first round completed on resume,
the trainer refits from all completed training orders in this session.
It compares each alternate choice with its immediate parent on a verified
common prefix, averages repeated choices per order and groups by decision,
phase, default card, monster presence and Linkage/Raye availability.
Groups need six orders, two opponents and two orders with an improved win
or turn-two kill. Removing any one training opponent must still leave a
mean score gain of 0.15 or more, no net decline in wins or kills and a
positive net change in at least one. A new context can differ from a
successful example in at most one of monster strength, back row, spell
threshold or interaction. Skip contexts with a known default kill or
a loss of a win or kill for that choice. Existing specific rules take
priority. The executor uses the normal choice if the card is unavailable.
See each round's `transfer.json` for the supported patterns and contexts.
The dashboard distinguishes total overrides from matched decisions and
shows the matched win and OTK differences. Only new rounds use this fit.

For searches outside these groups, the trainer can propose a trial using
at least four independent orders and two distinct public contexts, each
at most one feature away. It preserves timing, goal, monster presence,
default action and possession of Linkage or Raye when either is in the
choice being compared. The same leave-one-deck-out check applies. No
order may show a net win or kill decline in this local comparison.
The new rule needs direct win or kill gains in the destination context
against two different training decks. Until then, suggestions only order
experiments. Isolated later-turn gains can also suggest a repeat trial.
Only offered, untried branches qualify. Up to half the replay slots can
give priority to orders where a suggestion changes the next experiment
among the first 64 eligible orders. See `probes` in each new round's
`transfer.json`. Suggestions do not enter the exported model or holdout
policy. The dashboard separates verified training trials from evaluation
hands with offers, actual overrides and matched outcome deltas for each
decision window. Historical rounds without these counters are excluded.

To refit offline, pause first and wait until active rooms close. From
the same worktree root with the original build, deck and game inputs, run
one of the following commands with a fresh review folder on the same drive.

```powershell
$tools = 'WindBot/Tools/Executors/SkyStriker2026'
python "$tools/sky2026_offline.py" --out Artifacts/sky-refit
python "$tools/sky2026_offline.py" --out Artifacts/sky-review --pairs 50 --workers 6
```

The first command plays no duels. Both read the session database in
read-only mode. Use `--session` for a non-default session. The separate
output contains a frozen `plan.json`, a copy of the reference rules under
`rounds/00000/` and the experimental rules and C# under `rounds/00001/`.
No session leader, live build or installed bot changes. The second command
runs 100 duels against the nine reserved opponents. Pair counts must be
multiples of ten up to 500. Both arms receive the same orders. Opening five
and nominal six card multisets exclude the session's orders and duplicates
within the panel. Use a different `--seed` and repeat `--exclude-plan path/to/plan.json`
for each earlier panel when running another assessment. Real draws may
change during play. Retry an interrupted comparison with the identical
command and unchanged session to reuse complete receipts. See `Review.html`,
`result.json` and `pairs/`. Evaluation outcomes never supply training votes.

The executor rechecks visible pressure, blockers, engine access and a
supported finish when choosing removal, search or responses. It can retain
interaction for the next turn and set Lemnisgate in Main Phase 2 with two
grave pairs. The pressure estimate sums visible attackers, without trying
to predict hidden cards, future summons or actual damage through defenders.
An unsupported battle route is inconclusive. The bot still takes available
attacks and retains its existing lethal-line priority.

Learning starts in our second-turn Main Phase 1 and ends after turn six
or 64 logged choices. It covers selected Engage, Zero, Raye, Linkage,
Vision and Fallen choices, plus timing of eligible Ash, Widow, Droplet,
Fallen and Lemnisgate responses on opponent turns. A timing trial
can hold an otherwise accepted optional response. Attack emergencies and
recognized removal of the responding resource bypass that experiment.
Search prioritizes the least explored available window among the opener,
opposing responses and follow-up choices, breaking ties in that order.
Earlier choices must match before crediting a later alternative.
The final result and turn-two kill dominate bounded credit for public LP,
resources and boards at turn boundaries through the start of turn seven.
Counts in the dashboard include replayed alternatives. Long wins count
fresh orders whose baseline lost, with a later win and no discovered OTK.
Real duel RNG remains unknown. The two shared Game8-inspired
changes preserve Raye's attack before tagging through set back row and
keep Linkage available for the Kagari and Zero follow-up. They are
conditional WindBot decisions, independent of the experimental SKYNET model.

Each round plays the candidate and current comparison leader on the same
20 fresh orders by default, four per level. Those nine opponents supply
no training examples. A draw contributes zero wins. Required wins round up.
The default thresholds are 4, 4, 3, 2 and 2. A missing level prevents a
pass. The dashboard grades the current trial separately from leader selection.
A leader change needs an improvement in wins or turn-two kills without
regressing either, both overall and on matched pairs with changed choices.
No level may fall below the lesser of its prior wins and its required wins.
The small samples and repeated opponents cannot establish competitive strength.
Round zero is the starting WindBot build. No checkpoint is automatically
installed, copied into source control or published.

`export` copies the leader source and corresponding `AI_SkyStriker2026.ydk`
to `Artifacts/Sky2026-CrossTurn/review/` for manual review. Each round also keeps its own source under `rounds/`.
With a local 4962 room on port 7911, `Train-SkyStriker2026.cmd play`
explicitly tests the leader using WindBot and the local rule table. The
test client elects to play second. Normal Solo keeps the existing turn
preference. Use the existing build, regression and Solo sync procedures for
a reviewed source change.

#### Shuffled Sky Striker exam

The registered Alter executor uses parts of the
[Game8 opening analysis](../../SKYNET/Research/PolicyNotes.md#sky-striker-battle-routes).
The battle planner can tag Raye into Zero, use Zero's search instead of
its split, and recover Linkage with Kagari. A separate route saves Zero's
split for the end. Each summon and trigger still needs a real offer. The
old Hornet Drones opener requires a card absent from the Alter list.
An outstanding battle conversion defers voluntary self-chains while a
response from the opponent gets a new evaluation.
Before drawing, a normal summon or an offered starter search can be
projected through the same damage calculation. The projection assumes
an uninterrupted summon and does not create an executable offer. On a
quiet board the shared Link-1 material filter also checks whether a
rotation would forfeit a pending End Phase search.

The artwork checks compare the original selection ID with the physical
print. The executor compares normalized Id values and keeps RawId
for opening evidence. The ten artwork cases also check effect indexes.

When live Lua reading recognizes a face-up Field Spell that only applies
static stat modifiers with nonnegative ATK updates, the planner keeps
the current combat values and credits no future bonus. The field is
not treated as an interruption. Set cards and unrecognized effects
still prevent a lethal forecast. The bot can preserve a post-attack
replacement while awaiting the next prompt in those cases.

The live Lua recovery checks use [RDA](https://ygotac.com/red-dragon-archfiend_combo/)
and [Elfnote](https://ygotac.com/elfnote_combo/) as opponent examples.
When the host offers both answers, prefer to negate a monster search
or revival over destroying its source. A continuous spell or field
spell can instead be removed to stop its effect and preserve Ash.
Destruction can fail against protection. After a monster actually
extends the board, its self-recovery can warrant a response if it
may summon itself from hand and no hand activation of that name
was observed this turn. A possible follow-up does not prove its costs
are payable. Only public activation codes and observed summons persist
across chains, and this history resets each turn. No website data or
opponent deck label is consulted during play.

The battle search tracks a conditional finish separately when set
back row could interrupt. It can still prioritize attacking with Raye
before tagging out. An unknown defender blocks this projection.
The check restarts after public changes and cannot award exam credit.
The bot prefers a ready Camellia pair before an LP-granting draw.
More than three spells in the graveyard prevents the send from deck,
but a legal Link Summon can still reopen the main zones.

Kagari compares its Battle Phase attack before and after returning a
spell, including the replacement attack if Linkage is recovered.
When one additional negate can fund Linkage, the bot can preserve
Fallen for a defender that becomes targetable after battle. It checks
the actual offer again before delaying the Zero split.

A public effect that removes a newly selected attack-position group
can also catch the two pilots summoned in response. When both positions
are offered the executor can choose defense. The Lua reader recognizes
direct matching groups with a simple attack-position predicate. It
ignores negated links and makes no assumption for ambiguous filters.
Against a fixed removal target Raye can instead tag into Zero to
recover battle access through Linkage when the opposing lane is clear.

A pending friendly removal aimed at a monster delays a voluntary
Zero split when Linkage is still live. Against a lone set defender
the bot can spend Power before battle with a ready replacement chain.
This does not assume a hidden DEF value. During the opposing Main
Phase, protecting a two-body recovery takes priority over removing a
field that only changes stats.

**Opponent continuations from YGOTac**

The 27 December 2026 snapshot used the [sitemap](https://ygotac.com/sitemap.xml),
[deck combos](https://ygotac.com/combo_list/) and [starter routes](https://ygotac.com/route_list/).
Of 140 content pages, 134 contained steps and six linked to other routes.
The importer read 7,380 steps in 608 routes, deduplicated 12 routes and
found 3,656 examples with a single identified effect source and one
recognized result family. Only numeric aggregates ship with WindBot.

Run from the repository root with Python 3.10+, the Standard card
database and an MDPro4 install containing `Data/CID_Data/data.json`.
The first run requires HTTPS. The launcher defaults to `D:\Games\MDPro4`
and accepts `MDPRO4_ROOT`. It respects robots.txt and uses a 24-hour
local cache. Use `--refresh` to fetch again or `--offline` for cache only.

```powershell
$tools = 'WindBot/Tools/Executors/SkyStriker2026'
& "$tools/Learn-Opponents.cmd"
& "$tools/Learn-Opponents.cmd" --offline
python -B "$tools/test_sky2026_opponents.py"
Get-Content Artifacts/kb-albaz-elfnote/ygotac/coverage.json -Raw
```

The opt-in refresh writes a candidate `opponents.txt` and a coverage
report under `Artifacts/kb-albaz-elfnote/ygotac`. The report includes
page hashes, excluded paths, unresolved CIDs, counts and validation.
The model is frozen during play. To adopt a reviewed candidate, copy
only that numeric file to `$tools/opponents.txt`, rebuild WindBot and
run the live Lua recovery checks. No network or local training data
is required during play. Set `SKYSTRIKER_SCRIPT_ZIP` to the selected
script archive or use `MDPRO4_ROOT` for live effect interpretation.

The label records whether an effect product appears as an effect
source, material, activation or cost within the next three guide steps.
The lookup uses the public source type, current effect family and last
recognized opponent movement this turn. It backs off to broader groups
below eight samples and smooths rates toward the parent group with
12 prior observations. IDs are used for offline matching only.
No duplicate route votes twice. Unrecognized markup and ambiguous
results cannot establish a follow-up. The five-fold split by page
predicted 3,653 held-out examples with Brier score 0.1614 versus
0.1747 for the training-fold mean. Lower is better. Guide endings can
truncate continuations, and the label measures neither optimal play
nor wins.

During opposing Main Phases, a live field negate can preserve Ash
when the estimated continuation rate is at least 85% and both are
offered. The estimate also adjusts optional negation scores. Direct
threats retain priority, a blind draw does not set search history and
negated links do not advance it. With no supported signal, use the
existing handler. Search the decision trace for `opponent continuation`
and `preserve Ash` to inspect the input and actual choice.

On an attack turn, an available Ace and one opposing monster without
a legal negate target can favor searching a replacement. The check
considers both remaining Kagari and Zero access. It does not count an
unknown defender as defeated. In battle the bot compares a revealed
blocker with the next attack after recovery. It can split Zero to
remove a surviving blocker when the pilots are available. The estimate
does not predict the opponent's next response or guarantee a kill.

Before an LP-granting draw, the planner can project a pending Power
activation as Linkage material on an empty friendly field. It charges
for Kagari recovering Linkage and credits no draw or initial ATK bonus.
The line depends on the chain resolving and requires new offers for
each follow-up. The exam counts every shuffled deal, including hands
without a playable starter.

Hayate can attack directly past a blocker and send a missing LIGHT or
DARK Ace for a held Linkage. The battle planner checks the direct-attack
offer and recalculates after the send. If the prior field only modifies
stats, Ultimate Sky waits for the main phase before committing resources.
Variable or negative ATK modifiers still block a lethal forecast when
their impact on a future attacker is unknown.

A new quick-effect window after a search rechecks whether the normal
summon is still available. Roze waits in hand while the sole direct
attacker needs Linkage, including the turn Kagari recovers it.
Ultimate Sky accounts for a pending search across nested links.
Vision waits for a prior copy to resolve before spending another
mode. Lemnisgate prefers a blocker over an inert stat modifier.

With an empty monster zone, the planner compares resolving removal and
a set spell as possible Linkage material before using an LP-granting draw.
Two offered effect monsters can instead be reserved over two turns.
With no starter on an attack turn, Power can risk losing unused sets if
they have no current target. Future draws and survival of the set monster
are never guaranteed.

When another Kagari and a defensive option remain available, an opening
Linkage can recover a replacement for the attack turn. A pending Raye
tag or Zero split reserves the summon window even after tribute costs
move the source. An opposing response triggers a fresh chain decision.

Before the normal summon, the executor can project an offered banish
against a single blocker. It preserves the Main Monster Zone while
Kagari recovers a replacement. Early-turn diagnostic logs record the
bot's resolved draws and cards entering its own hand or monster zone.

When both are offered, Droll takes priority over Maxx "C" after an observed
opposing search or draw outside the Draw Phase. This includes windows after
Maxx "C" has resolved. A resolved Droll prevents further draw commitments.
A negated Droll leaves the next summon window available. Maxx "C" requires
a public summon operation in the latest live opposing chain link or two
face-up materials including a fresh arrival in the current opposing Main Phase.
The speculative play preserves the last partner for a surviving body.
An inherent summon from an empty board can still go unanswered.

For a single discard after a draw, the executor compares remaining access
to a starter, attacker replacement, search and draw. The last two come
from possible Lua operations when live reading is enabled. Conditional
effects may remain unusable. These options never add unknown cards to a
damage forecast. The comparison does not cover every multi-card cost.

With no attacker or modeled route, the idle planner can reserve one
offered refill. The decision log records `resource plan=` and its
`PlannedRefill` handler. Only a subsequent activation and draw confirm
resolution. The planner counts potential face-down responses and public
quick effects on the field and in the graveyard separately from hand
size. These counts help sequence Vision before a search. They do not
establish legality or prove that an opponent holds a hand trap. When
access is missing, independent Upstart copies retain separate discard
value and a duplicate settable Quick-Play can be held for Vision.
Engage checks for a missing normal starter before learned preferences. It
can retain a planned Linkage when an offered Reinforcement already
covers Raye, or the normal summon was spent and a live Link attacker
is ready. See `search missing=replacement` in Debug logs.

At the opponent's End Phase, Zero can trade for the last defender
when a Linkage attack is available next turn. The executor checks
the surviving pair and Azalea offer again in Main Phase. Removing a
second card requires four spells in the graveyard to retain Azalea. A
field whose only visible modifiers are nonnegative ATK adjustments
and DEF changes can stay in play. The optional destruction is skipped
with fewer than four spells when it would cost the Linkage attacker. For
stat penalties expressed as integers or branches returning integer
literals, the setup discounts each affected attack by the worst cumulative
loss. A direct Lua single-attribute filter limits the penalty to matching
attackers using the configured card database. Unknown filters still count
all five attacks. Unresolved formulas do not qualify for that estimate. Before
discarding, a live Fallen with Albion access can break a tie when it
is the only removal of that name for a single defender.
Neither a predicted removal nor a future draw certifies lethal.
Before paying Upstart's LP increase, the battle search can test an
offered Hayate conversion. Against a lone defender, Hayate can send
a missing second spell for Lemnisgate, leaving the spent Linkage
available for Kagari. The actual recycle still checks both pairs
and its target. See `Hayate prepares second recycle spell` in Debug logs.
These checks use visible resources and cannot predict a hidden response.
When setting fuel would yield to an offered normal summon, the planner
also excludes that set from its first step. If the turn would otherwise
skip battle and Main 2, the closing handlers can set interaction at the
end of Main 1. They still leave the fifth spell zone free. Against
an empty monster zone with defensive resources in reserve, a projected
attack through Raye and a Zero search can still justify battle below
lethal. This line never changes the lethal flag or the exam score. With
an unspent Kagari and the same reserve, the executor can also recover
Linkage if the battle model finds an attack after the replacement.

The planner checks the damage available after an offered search both
with an existing attacker and before a normal summon. If a split lacks
a legal source for either pilot, the planner can instead search another
replacement and reserve the Main Monster Zone until the last summon.
A hand extension is counted once. Each response invalidates a prediction.

On an opening with no direct access, the bot can protect a draw until
the opponent's End Phase if no other field cards would be lost. This
can leave fewer set responses. A separate fallback sets a defender
for Camellia and Kagari. Both materials must actually be present on
the following turn. Losing that defender, a search lock or a draw
without an engine card can still leave the hand unable to finish.

Use Windows x64, Python 3.11+, Visual Studio MSBuild with .NET Framework
4.8, a matching 4962 server and a local Data snapshot containing
`cards.cdb` and `script.zip`. From the Alter checkout root, choose a
fresh output path on NTFS for each build.

```powershell
msbuild WindBot/WindBot.sln /p:Configuration=Debug /p:Platform="Any CPU"
python -B WindBot/Tools/Executors/SkyStriker2026/sky2026_exam.py --game D:/Games/MDPro4 --data Artifacts/kb-albaz-elfnote/official/Data --out Artifacts/alter-exam --games 20 --workers 3
```

The runner checks Main and Extra against the game Deck copy of
`AI_SkyStriker2026.ydk`, ignores Side, shuffles both Main Decks independently
and enables server shuffling. Seats alternate. The ordinary Debug executor
uses live Lua and its embedded rules. No training or promotion occurs.

A set spell can also start Linkage into Kagari. The planner checks the
current LP, defender, remaining Extra Deck and the damage available after
recovering Linkage and converting Kagari to Hayate. The projection expires
after a different action. Paid draws are checked against the same window.
Hayate can prepare a missing attribute or the second recycle pair for
Lemnisgate. A Linkage still on the stack counts toward that pair only
when its recovery is no longer available.

Before the turn changes, Zero can remove a set card for a replacement
attack sequence. Remaining sets are still possible interruptions.
When a defender leaves before battle, a remaining field spell with
only stat effects can change the damage estimate. An untargeted Raye
keeps the attack opportunity if the same battle entry is available.
After a targeted removal in battle, the executor can replace Zero through
Linkage or project a fresh attack after paying Raye. This projection omits
the interrupted attack. A group wipe calls for a separate defensive check.
The exam flags a projected finish left open at the end of battle or turn
and records whether an opposing chain link was observed in that interval.
A chain link alone cannot establish why a line failed.

With an offered Upstart and a single visible normal attacker, the bot
can compare the unextended Raye line against current LP. It can try the
draw when the projected attacks fall short and an extra Linkage could
cover the increased LP. This check never assumes which card will be drawn.
A field modifier can still change the damage of future summons. The
executor checks the field again after resolution. With Raye and Roze as
materials, the setup accounts for both LIGHT and DARK before pricing
the two Linkage boosts. After a spent Zero search the bot can still
recover Linkage through Kagari when only stat effects remain.

A later hand without a starter may still offer two low-level Effect
Monsters. The executor can set one and check for a surviving material
on a later turn. With four spells already in the GY it can convert
Camellia to Hayate for a battle send and a Main Phase 2 recovery.
Neither the defender surviving nor the second action is guaranteed.

With a normal summon still available, the executor can hold Linkage
through a resolving search even after the last monster leaves. A visible
stat-only field does not require an extra defender. An offered Engage
with its bonus draw can take priority over Upstart when the planner
accepts the search. The next prompt checks the new hand and LP again.

For the first summon of a two-Ace line the planner uses an intermediate
score. It still rejects a terminal state with a required spell locked
behind an occupied main zone. With three spells already in the graveyard
and search and draw available, Camellia can send Engage for recovery.
Kagari and Engage are checked again against the actual offers.

When the opponent has no monsters, two Aces in defense may have a
finish if both position changes are offered. A conditional attack line
against set cards can give way to Azalea if the spell count preserves
the attacker. At attack declaration the target can still be marked
unspent. Replanning a Linkage response removes that attack from the
damage projection and requires an additional attack after replacement.

The executor records monsters actually transferred from the opposing
field by Widow Anchor or Triple Tactics Talent. Before reserving the
normal summon for Main Phase 2 it projects an attack with an offered
Ace. A finish that needs a transferred monster remains conditional
until the engine offers the attack. A revival does not grant the same
permission, and control changes and the turn boundary clear the record.

With Linkage available and a live Hayate line, the normal summon
search can precede committing a spell as material. A friendly spell
chain on the Raye summon does not by itself make the partner safe to
summon. The executor checks the replacement again after the chain.

The battle search may project through a face-up Effect Monster when its parsed registrations contain only ignition or normal-summon triggers. This is conditional damage. Unresolved scripts, dangerous defenders and face-down monsters still block the projection. Before using Upstart or taking control voluntarily, the executor checks an offered Hayate conversion and counts the departing Ace as grave access. A response or changed offer requires a fresh decision.

When a set threatens an otherwise sufficient attack, the executor can set a spare Upstart only if the modeled Kagari restart still reaches current LP without the attacker. It rechecks the actual empty board and the remaining spell before selecting fuel. This models a single interruption and does not identify the set or assume another response will succeed.

Power tracks the declaration on resolution and checks remaining attributes at dispatch, including fallback sets and the Albion hand choice. A committed Linkage cost may still be set. A live group removal blocks extra replacement attackers. Targeted removal can instead trigger a replacement when a passive defender remains. Engage rechecks a redundant normal summon against the live Linkage option.

The supplied Sky Striker notes informed two conditional continuations. The Just Roze line by Mochi uses Shizuku to put an otherwise inaccessible partner in the grave and waits for its search to resolve before Linkage. The Roze and Linkage line by combatant uses Amatsu to cover DARK before Hayate, then checks for a spent Roze and a real Link arrow on the grave trigger. The trigger is optional and its additional attack is excluded from guaranteed damage. These decisions use the existing Alter list and do not import the sheet or add missing cards.

The Lemnisgate check values the last blocker by the damage its removal opens, including an unknown face-down monster. It still requires enough distinct pairs to return a card and discounts Kagari for spells removed. A live bounce that opens the deciding attack takes priority over an LP-granting draw.

An exposed attack can spend Vision on Mystical Space Typhoon before battle when drawing would cost the last replacement. The executor keeps that replacement while its Ace leaves as cost, including mixed chains. It also checks the live Engage bonus before voluntary control. The conditional combat check recognizes summon-only procedures and self summon triggers from initial Lua registrations.

Face-down monster material is also subject to the pending Power sweep. The executor keeps it in hand until the last declared attribute is confirmed, then checks the legal pair again.

When the starter alone falls short and a real face-down spell can fund the alternative, Engage can choose Linkage to reach Kagari and Hayate. The setup projection reserves one search, ignores unknown draws and checks the actual follow-up offer once the search has resolved.

With no known starter and Power available, a lone 1800 DEF effect monster can be set for a future Camellia. Waiting until the next own Main Phase avoids sweeping the defender during the opposing End Phase. The draw remains uncertain and the executor checks the surviving body, flip offer, current spell count and actual hand again.

An available pair can spend Vision on removing a set when both spells fit the mill condition. Roze stays in hand if it would block an existing replacement sequence. The executor also preserves an offered Engage with the bonus draw before turning a friendly spell into Linkage fuel.

The recovery line can dig past an idle Ultimate Sky on a clear field. It prefers a redundant trap payment when the remaining draw needs room for a search. With three spells and an available pair it defers voluntary removal until Camellia has sent its card, then rechecks the field. Defensive coverage can also support a single durable set when there is no starter.

The opening discard considers whether two low-level bodies can be joined across turns. A sole removal with a real Extra Deck cost can be kept to protect the defender before an attacker is known. The executor still requires a legal target when the response is offered.

When Power has an empty-field draw window and Linkage already has potential fuel, the executor keeps the main zone open unless removal can defend the lone material. A known two-body line still takes priority over the speculative draw.

The battle route checks an optional Roze revival as well as her hand trigger before filling the main zone needed by Linkage. A returning Ace receives a fresh attack estimate on a new summon. A move between monster zones retains its existing attack state. The engine still decides which attacks are legal. During the opponent's first Main Phase Zero can split in an open window against two face-up materials including an attacker that can beat or trade with it, with a replacement route available. Discard comparisons preserve a sole banish option when a replacement attack is funded. Live Lua threat ranking recognizes a subset of continuous effects with a fixed damage amount on an opposing chain resolution. This is a risk estimate only. Additional conditions, dynamically computed damage and scripts outside the supported forms may change the outcome. The recovery checks above cover these decisions separately from shuffled duel results.

When Roze is the only partner in hand, Reinforcement can fetch Raye while the normal summon is still available. With two copies of Roze and no replacement spell, the bot can use Kaina to trigger the second copy and preserve Hayate. It checks the actual bodies before attempting Camellia and requires the graveyard spell count to allow its send. For the Kagari to Hayate line a second set trap can pay for Linkage without increasing the projected spell count. The final trap remains available as defense. The direct attack projection reads positive fixed ATK modifiers with an explicit two-sided monster range and exact attribute filter. It can preserve that bonus by setting the payment for Linkage instead of negating the field.

When a live field modifier coincides with a weakened attacker, the controller can project a line after removing that field. It rechecks the actual ATK at resolution because unrelated modifiers can remain. If the first attack is exposed to a set card, Engage can secure a replacement before Raye fills the main zone. After a missed hit, Zero compares the damage from one further search with the available attackers and its shared effect limit. To reserve a fragile first material, the bot checks for set removal with a payable Extra Deck cost and an independent negate that works with an occupied main zone. A lone reusable defender can still seek a partner with Power if the visible board strands the sets. The decision risks the end-of-turn penalty and never assumes what will be drawn. The normal recovery checks exercise both the protected and exposed cases.

The chain checks match direct interruptions to the preceding activation and field negates to their declared targets. Zero, Fallen, Power, MST and Azalea can skip a covered card while keeping other targets. A visible counter can reopen a response. A confirmed negated activation of a persistent spell or trap is remembered until the card moves, activates again or the turn changes. Continuous locks and immediate combat needs can still warrant removal. Unrecognized script effects and unknown future responses remain uncertain.

The recovery checks include Tenki with Ash, a public counter, two copies and separate lethal pressure. Run them with `-LiveLua` for the script-based counter check. The 40 shuffled Dragunity diagnostics on this change produced 13 decisions where Zero skipped an answered source. Eleven held the split and two removed another card. This single opponent sample does not establish a change in Solo difficulty.

Zero selects the card to destroy during resolution. While its split is pending, Fallen, Power and Mystical Space Typhoon exclude that exact card from new removal decisions. A negated split releases the choice. Zero also checks earlier targeted removal and rechecks the available cards when it resolves. In the opposing End Phase, Raye can use an open chain window to summon Shizuku if an Extra Monster Zone is available and a searchable spell name remains outside the graveyard. The bot checks the search again when Shizuku is offered. The recovery suite exercises both room decisions and the cases where the bot must hold its response.

On a quiet board with an empty Main Monster Zone, the planner and executor preserve a newly summoned Shizuku for the End Phase. A copy in hand or set does not exclude a spell name. If no search remains or a defensive rotation is needed, the bot can skip Shizuku when the host offers Amatsu directly with the same material. The recovery checks cover duplicate Widow Anchor access, the direct summon, and exceptions for a visible attacker or an older Shizuku.

Opening Engage keeps the planned search so a funded Linkage into Zero can lead to Widow Anchor on the next search. After the last Linkage, equal nonlethal damage can favor a direct Hayate attack with a useful send. The attack must take no more steps and the send is checked again after battle. The recovery suite covers the two opening searches, both Extra Deck orders, a higher damage finish and graveyard replacement. In a separate shuffled 40-game diagnostic against Dragunity, all four logged Hayate continuation choices led to the intended send. The sample had 38 wins including 19 first-attack finishes. It does not qualify a difficulty change.

The idle planner commits a Linkage destination to that activation. The
Extra Deck prompt checks the actual offers. A missing target is logged as
`Linkage replan unavailable`. Engage resolves its ranked list against its
own prompt. A planned Zero search keeps its target when offered. Optional
Roze and the Camellia send are separate windows. The executor checks the
pair again after the summon and avoids crossing the four-spell limit with
Vision before the send. The quick-effect prompt following a summon
can still contain stale Main Phase offers. With two eligible materials
or a live Camellia, the bot defers Vision to the next idle prompt and
checks the actual options again. Vision can wait when its search is spent and
drawing risks the last Linkage. A lone set Power can draw in the opposing
End Phase or chain to removal even with follow-up in hand. The executor
also checks for exposed Aces and for control changes that block spells.

Inspect the Review column and the matching turn and line in each client
log, including wins. A tactical override may be an earlier lethal battle
offer. A passed Power before a field loss does not prove it was targeted.
A pending Zero search ends when the host returns to an idle menu. The
simulator shares the once-per-turn allowance across Zero copies and across
its two effects. A name under a lingering negate may still attack. The
battle planner discounts its unavailable effects, including Kagari recovery,
Raye's tag and Zero's search or split. Recheck availability when the turn changes.

Review a returned monster only when the server offered that attacker and
the log contains no corresponding declaration. Match direct and targeted
attacks before the phase change clears the attack marker. Older logs
without offer evidence cannot establish a missed attack. Simultaneous
copies with the same public name may be indistinguishable in the log.
Review flags have no effect on the grade or training reward. The report
cannot reconstruct unseen legal branches or certify optimal play.

Opt-in training can compare `mainRoute` choices among closely scored
first actions with the same main-zone availability. A modeled finish,
an exposed lethal threat and the two-Ace conversion are excluded. Matched
branches ending in the same non-OTK result also compare the next turn
snapshot, with a maximum adjustment of 0.2. Frozen exams never fit or
promote rules. Run the offline checks from the checkout root with
`python -B -m unittest discover -s WindBot/Tools/Executors/SkyStriker2026 -p "test_sky2026*.py"`.

Mokey Mokey and Mokey Mokey King require lethal on the first eligible
battle turn (T2 going second, T3 going first). Passing without attacking
uses that window. Dragunity requires 8000 or more opposing LP to zero
in one own turn. The only exception is a verified no-access hand that
survives and later wins. Each opening gate requires 20 qualifying games
out of 20. Then each non-Rush LV3 opponent requires at least 15 wins
out of 20 on the same build. The Solo roster at upstream 6873fa7b lists
45 such decks after excluding SkyStriker2026. The exam reads the current
roster at startup. Previous panels and smoke duels do not count toward it.

The OTK rate divides qualifying kills by valid games. Survive wins and
losses have a separate denominator of all verified no-access games.
A later win in that group stays in Survive even after an 8000 damage
finish. A dash means there were no such games. Other wins count only
toward the overall win rate. An invalid room blocks the gate.

The offline scorer uses the opening and resolved draw log through the
first attack window. It recognizes a narrow subset without starter
access, an unspent draw or a two-turn material pair. It rejects extra
material, missing observations and unsupported lines. Version 2
checks draw-mode limits on T2 and allows an observed lone Roze into
Hayate only with no evidence of opposing material access. An unsuccessful
planner search alone cannot qualify. This is a conservative check for
this Alter list, not a general proof for arbitrary decks. Run
`python -B WindBot/Tools/Executors/SkyStriker2026/test_sky2026_exam.py`
from the workspace root for the score and denominator checks.

Inspect `index.html`,
`exam.json` and the linked raw logs. Exit 1 indicates a failed threshold
and 2 an invalid stage. A sample cannot guarantee every possible deal.

#### Sky Striker 103 room review, 28 December 2026

Open issues from build `d84c93cb`, Alter 40+15, loss on turn 4 with the opponent at 8,000 LP. No policy changes or qualification results. The numbered evidence is local to this checkout. From its root, open it in PowerShell with `$i = 0; Get-Content -LiteralPath 'Artifacts/kb-albaz-elfnote/room103-20261228-002505.log' | ForEach-Object { $i++; "$i $_" }`.

**Decisions to reproduce first**

- **T1, lines 70–119 and 183–191.** Engage committed to Raye for a normal summon and tag. Linkage resolved first and already summoned Zero. Engage still fetched Raye, then Reinforcement of the Army took Roze. Recheck the missing role at the actual search prompt. Compare the branch where Linkage is stopped and Raye is still needed.
- **T2, lines 345–378.** Mystical Space Typhoon targeted Widow Anchor. Both Widow and Ash were offered against Swiftwind Panther Warrior at chain link 4. Ash stopped the effect and Widow went to the grave unused. Compare legal answers by the cards left after resolution. Also check the cost of using Droll after Maxx “C” drew two cards at lines 318–342.
- **T2, lines 370–405.** Zero correctly held during Ash. In the next chain, `break-pair=True` bypassed the 3,000 threshold with a score of 1,000. A Sheep Token took the destruction and Panther stayed. Account for visible replacement effects before splitting. Check the defensive value of committing another Roze from hand when Raye and Roze are already present.
- **T3, lines 836–856.** Card `101308066` appeared as unknown even after activation. Hayate became Fusion Material for Red-Eyes Black Dragon Exceed. The selected base archive lacks the script. The local `Expansions/ygopro-super-pre.ypk` contains `script/c101308066.lua`. Check script coverage and response timing only after public reveal. Replacing Hayate with another face-up monster need not prevent the Fusion.

**Alternatives to verify before changing priorities**

- **T3, lines 719–765.** Widow planned to take Panther for Zeke. Ghost Ogre removed Panther but its effect still summoned Alligator’s Dragon Knight. Compare removal with preserving the steal if the original target survives. Distinguish destroying a source from stopping its effect.
- **T3, lines 898–993.** Power banished Jinzo. Exceed resists activated monster and Spell effects. Check the trade between Shizuku’s search and Amatsu, then compare setting the last Linkage with keeping it in hand. A set was offered in Main Phase 2. Check for a real payment and an open main zone on the next turn.
- **T4, lines 1112–1150.** After the direct hit, 4,100 LP remained. Graceful & Skull Dice targeted Kaina. Lemnisgate was offered from the grave before and after Kaina responded, and both windows passed despite a predicted field loss. Kaina stopped Insect Queen, Dice destroyed Kaina and Exceed attacked directly. Verify the available Link destinations and remaining damage before claiming a save.

#### Sky Striker 104 room decisions

The seven checks follow the public board and the current server offer.

1. Reprice a starter search when an Ace has arrived before Engage resolves. Preserve access if the intervening summon failed.
2. Spend a threatened Widow on a live effect before sacrificing another answer. Recheck targets already covered by an interruption.
3. Prefer Droll over a competing draw window and wait for fresh summon evidence before committing Maxx “C”.
4. Track a destruction substitute on the token created by the observed effect. A split that already supplied both pilots needs a further Roze only against visible lethal through the existing defenders.
5. Keep a pending control target alive when destroying its source would still let the effect resolve. Release that protection if the steal is challenged.
6. Recognize a revealed Fusion operation that merges the opposing monster group into its material pool. A face-up replacement can still be consumed. With two confirmed attributes Power can contest the lone visible partner. Other materials may remain.
7. Keep the last Linkage available for defense with a legal payment. Let Kaina stop the attack before spending graveyard Lemnisgate to leave a targeted zone. Recheck available Link destinations. The original Amatsu exchange did interrupt a recovery and revive Raye, so the trade remains available.

#### Sky Striker battle responses and ownership

Run the expanded recovery and planner commands below in fresh output directories.
The recovery fixtures exercise the following decisions from the next room game.

- Compare current ATK with Raye's battle position before tagging. Equal positive ATK trades in attack position. Equal DEF survives. A targeted effect can still justify leaving.
- Reserve a planned Kaina attack stop only while the accepted tag can answer the attacker. Keep a second answer available if the first is challenged. After resolution, track the affected monster through the opponent's turn, dropping the stop on leaving the field or turning face down. A stop still permits monster effects. Check the debug entries `hold tag through safe battle` and `attack stopped card=` against the subsequent actions. Resolution is inferred from the visible target and reported negation, so an unreported immunity can still invalidate it.
- An Ace transferred from our field or graveyard does not by itself establish an opposing Sky Striker deck.

These are synthetic callbacks. Confirm subsequent attacks, removals and End Phase returns separately in game logs.

From the repository root, use a Debug or Release build, matching English database, base scripts and a standard expansion containing the public Fusion example. These PowerShell commands run the expanded fixtures in a fresh shell. Use fresh output directories.

```powershell
$env:MDPRO4_ROOT = 'D:/Games/MDPro4'
$env:SKYSTRIKER_SCRIPT_ZIP = "$env:MDPRO4_ROOT/Data/script.zip"
$env:SKYSTRIKER_LIVE_EXPANSIONS = '1'
$tools = 'WindBot/Tools/Executors/SkyStriker2026'
$db = "$env:MDPRO4_ROOT/Data/locales/en-US/cards.cdb"
& "$tools/Invoke-SkyStrikerRecoveryChecks.ps1" -BotExecutable WindBot/bin/Debug/WindBot.exe -CardDatabase $db -OutputDirectory Artifacts/SkyStriker2026/room104-check/recovery -LiveLua
& "$tools/Invoke-SkyStrikerPlannerChecks.ps1" -BotExecutable WindBot/bin/Debug/WindBot.exe -CardDatabase $db -OutputDirectory Artifacts/SkyStriker2026/room104-check/planner
$env:SKYSTRIKER_LIVE_EXPANSIONS = '0'
```

The room launcher opts into the configured game expansions even with a copied base archive. Set `SKYSTRIKER_LIVE_EXPANSIONS=0` for frozen runs. A copied archive alone stays isolated by default. The reader inspects Lua text without executing it. It recognizes specific operation patterns, including a single token creation with an explicit listed-code replacement. Unsupported callbacks and ambiguous recipes can remain unknown.

The build 103 executable missed 11 checks on the same expanded suite. Build 104 passed all 284 recovery and 106 planner checks in Debug and Release. A separate native diagnostic used eight shuffled single duels per opponent, both seats, unchanged Alter 40+15 and frozen base scripts. Results were 8/8 each against MokeyMokey, MokeyMokeyKing and Dragunity, 2/8 against DarkTimeWizard, 5/8 against Orcust and 4/8 against Salamangreat. Across these games 11 wins were first-attack OTKs, two of two qualifying survival games were won and 22 wins were later finishes without a proven brick. The reader matched 77 activations whose impact remained unclassified. This sample neither qualifies the three gates nor establishes a Solo level. No promotion or training was performed.

#### Comparing Sky Striker board decisions against a frozen leader

Use an isolated candidate checkout. Keep the reference build, trainer
database, rules and deck intact. This comparison requires the same game
inputs as the original session, Python 3.11+, Windows x64 and the Debug
build from each checkout. Place output on the same NTFS volume as the
reference cache. Run from the candidate root after building both WindBot
configurations. Set the reference path to the original checkout.

```powershell
$tools = 'WindBot/Tools/Executors/SkyStriker2026'
$ref = 'D:/ygopro/John/SKYNET/Artifacts/sky-cross-turn'
$game = 'D:/Games/MDPro4'
python -B "$tools/test_sky2026_train.py"
python -B "$tools/skystriker_recovery_native.py" --board-only --bot-exe WindBot/bin/Debug/WindBot.exe --data-root "$game/Data" --server "$game/MDPro4_Data/Plugins/x86_64/ygoserver.dll" --output-dir Artifacts/board-native
python -B "$tools/skystriker_recovery_native.py" --feedback-only --bot-exe WindBot/bin/Debug/WindBot.exe --data-root "$game/Data" --server "$game/MDPro4_Data/Plugins/x86_64/ygoserver.dll" --output-dir Artifacts/feedback-native
python -B "$tools/skystriker_recovery_native.py" --power-only --bot-exe WindBot/bin/Debug/WindBot.exe --data-root "$game/Data" --server "$game/MDPro4_Data/Plugins/x86_64/ygoserver.dll" --output-dir Artifacts/power-defense
python -B "$tools/sky2026_compare_board.py" prior --reference $ref --cycle 52 --out Artifacts/board-check --game $game
python -B "$tools/sky2026_compare_board.py" trial --reference $ref --cycle 52 --out Artifacts/board-check --game $game
```

The first command for the reference freezes a plan with up to three
historical base wins and three losses per LV3 training deck plus 50 fresh
reserved orders. Both clients replay the orders. Only the Sky executable
changes and both Sky runs use the same rule file. Reuse the exact command
to retry incomplete rooms. A changed build needs a new output folder.
For an independent LV3 panel, run both arms in another folder with
`--per-group 0 --fresh-level 3 --fresh 40 --seed 1895100031`. Supply
`--exclude-plan Artifacts/board-check/plan.json` and repeat that option for
each prior offline panel. The tool also excludes the session's recorded
and pending orders. Frozen order does not fix the server RNG.
The per-room `seconds` includes setup, both players and cleanup. Board
trace counts include unchanged choices and cannot establish causality.
No scores or rules are written to the original session.

On 2026-12-20 the board trial used the 1,351 rules from round 52.
The executor separates targeting protection from destruction protection,
keeps an available Zero answer across chain resolution, and weighs the risk
of a temporarily negated blocker returning. The checks cover Winda, both
Chaos Dragons, Hu-Li and Max Metalmorph. This is partial card coverage.
The Debug and Release builds each passed 103 planner and 31 recovery
checks. All 15 scripted native fixtures passed. The two new fixtures
failed on the reference build and passed on the candidate. Zero destroyed
the set card after splitting and Lemnisgate returned Chaos MAX with two
recycle pairs. Fixture setup and termination are artificial.

On the same 70 LV3 training orders the reference won 44 and the final
candidate won 47, with six gains, three losses and six OTKs per build.
The first experimental change had tied 44 each. Fourteen changed outcomes
were replayed twice to investigate regressions. The final version retained
three consistent gains against BlueEyesMaxDragon and no consistent losses
within that selected subset. The reserved 50-order panel tied at 20 wins
and one OTK each. An additional 40 independent LV3 orders tied at 14 wins
and four OTKs each. These comparisons do not justify promotion.

The Himmelsjäger replay checks use public actions from eight December
duels. Replay packets establish actions and outcomes. They cannot establish
the entire offer list or prove which alternative would have won. The
mirror is a positive example. The old Apophis opening with Hornet Drones
requires that card in the main deck. The current training list sides it.

The feedback subset above reconstructs five situations with the original
card scripts. Omit the subset flag and use a new output directory for the
full suite. The Rank V test borrows Tiras with Kagari and Roze on board.
The executor checks for a second Link before committing the first, then
checks the next real summon offer. It covers up to three face-up bodies
after battle when Engage is available or a borrowed monster can be spent.
It skips boards containing Zero, which cannot be Link Material. The other
fixtures cover a lone Raye in Main 2, Hayate sending Engage before Kagari
recovers it, Amatsu trading on attack declaration without Raye in grave,
and avoiding lethal Reflect Bounder damage at 1,300 LP. The constructor
sets the starting position and ends the fixture artificially.

Dispatcher checks cover Azure-Eyes protection at resolution and expiry,
the deliberate Shizuku and Multirole recycle, Zero escaping a targeted
effect before Maxx C, a conditional Field Spell response, Widow Anchor's
optional steal and keeping a spell zone open. Linkage needs its fuel to
reach the graveyard. The redirect check covers resolved Dimension Shifter
and active Arise-Heart. Other replacement effects need separate coverage.

On 2026-12-20 the feedback build passed 103 planner and 44 recovery
checks per configuration, 42 Python checks and all 20 native fixtures.
Of the five feedback cases, only lone Raye passed on the preceding board
build (`b07cd556`). Comparing each build's trial receipts on identical
orders with round 52 frozen gave 47/70 historical LV3 wins on both builds.
Among the eight changed historical outcomes, two losses repeated across
all three runs per build (Blue-Eyes order 19263237 and Toadally Awesome
order 19288211). The other six pairs varied between runs.
The previously reserved orders moved from 34/90 to 37/90 wins, including
17/50 to 19/50 at LV3. The two builds each recorded 11 OTKs across the
160 orders. These are reused samples with variable server RNG. Keep the
feedback build separate pending further evaluation.

The Daru defense checks use the public sequence from the December 20
game. All eight added dispatcher checks failed on `35e3c814` and passed
on the defense build. They cover Power timing, duplicate sets, Attribute
reset, the protected Alligator and the Queen's earlier chain link, Zero
removing a direct attacker, and Raye selecting Kagari when a second
Graceful & Skull Dice is visible in the graveyard. The simulator sends
the same activation description for both Dark Time Wizard modes. The
choice to trade Zero therefore depends on the visible attacker and cannot
predict a coin result. The Queen protection list is limited to known
monsters from the selected Lua snapshot.

The Power subset includes two turn-one setups with Widow and Imperm
already set. The fixture removes those cards on turn two to reconstruct
a later battle window. One case verifies a direct attack was stopped by
banishing the attacker. The other checks that the bot kept Power set with
another monster on its field and a survivable attack. These fixtures do
not reproduce the entire human duel.

The defense build passed 103 planner and 52 recovery checks in both
configurations, 42 Python checks and 22 Debug native fixtures. With round
52 frozen, the previous and current trial receipts show identical results
on all 90 reserved orders (37 wins, including 19/50 at LV3). Historical
LV3 wins changed from 47/70 to 46/70 with three gains and four losses.
Both builds recorded 11 OTKs across 160 orders. Two further runs per
changed historical order using the previous embedded export and current
Debug build repeated the Metalmorph and Blue-Eyes gains on both runs.
The other five pairs varied. The defense changes have no demonstrated
aggregate win-rate gain.

Local validation on 2026-12-19 covered Debug and Release builds, 92 planner
and 18 recovery checks, six native recovery cases, five fixed openings,
two mirror completions and eleven offline trainer tests. A separate short run
paused after eleven duels and resumed to 48 unique match IDs. Its second
round exported six choices. That source built in both configurations and
passed the five native opening checks. In one training order against Mokey
Mokey, two Engage selections cut the winning turn from six to two. With
the exported build, three second-player repeats of that order won on turn
two and one first-player repeat won on turn five.

The earlier 40/15/15 session completed one round of 80 duels. On sixteen validation
orders the starting code won fourteen and the candidate won thirteen.
Both recorded one turn-two kill. No candidate override fired on those
orders. The starting code stayed in front. The comparison now additionally
requires an improvement on changed choices, even when the total improves.
Neither repeated orders nor this small comparison establish a general gain.

On 2026-12-19 the alternate-art build passed Debug and Release compilation,
103 planner and artwork checks, 18 recovery checks and 16 trainer tests.
The native suites passed ten controlled recovery cases including four Power
scenarios, five previous openings, three alternate-art openings and two
mirror completion audits. These use an explicit 4962 host and English CDB.
The draw fixture observed Raye, Zero and Kagari effects, a draw of two,
one discard and a surviving board. The fourth Attribute came from Hayate in
a separate fixture where the host checked both negated monsters and board
survival. The other two fixtures exercise the conditional lethal and hold.

One independent baseline order per opponent yielded 5/7, 10/12, 10/14,
12/31 and 0/4 wins from LV1 through LV5. This sample missed every target.
Toon won on its first turn. The runner now accepts an opponent-first
opening deal and a confirmed first-turn LP loss without requiring a second
draw phase. That encounter supplies no turn-two decisions. A separate
four-hand training run with 20 paired evaluation orders finished 50 duels
and credited no new rules. Those results do not establish a learned gain.

#### Fallen and Lemnisgate checks

The WindBot executor evaluates removal into battle during its own Main
Phase 1, including turn three. It skips an active El Shaddoll Winda as
a destruction target. An offered Fallen can remove a low-scoring blocker
when that leads to sufficient projected damage. The projection checks a
face-up field of up to three opposing cards, an available attacker or
offered Raye summon, payable Lemnisgate pairs for the remaining targets,
and the resulting spell count and Attributes. The actual battle plan is
recomputed after effects resolve. Grave triggers, protection not covered
by the model and new responses may still change the outcome. The offline
trainer continues to sample its supported turn-two choices only.

After a Debug build, run just the three Fallen cases from the workspace
root using Python 3.11+ and a fresh result directory.

```powershell
python WindBot/Tools/Executors/SkyStriker2026/skystriker_recovery_native.py --fallen-only --bot-exe WindBot/bin/Debug/WindBot.exe --data-root D:/Games/MDPro4/Data --server D:/Games/MDPro4/MDPro4_Data/Plugins/x86_64/ygoserver.dll --output-dir Artifacts/sky-fallen-check
```

On 2026-12-19 a controlled turn-three setup based on Daru vs Shaddoll-v14
used Fallen in the Enemy Controller slot. The setup supplies the visible
board and resources, with real card scripts handling offers and resolution.
The earlier bot targeted protected Winda and needed Zero's split to win.
The revised one destroyed Ariel, returned Winda and Schism using three
pairs, then dealt lethal against 9,200 LP with Raye, Hayate, Kagari and
Zero. Hayate sent a Spell in this fixture, so Kagari reached 3,400 instead
of the replay's 3,300. Additional checks covered only two payable pairs
and a lone protected Winda. These fixtures use synthetic decks and do
not count as training, win-rate estimates or a full replay reproduction.

## Mikanko executor

`Deck=Mikanko` loads `WindBot/Decks/AI_Mikanko.ydk` (40 Main / 15 Extra).
The executor ranks legal action offers using public board state and own resources,
supports Noble Twins, Diviner, Ohime and Ceremony–Sanaki recovery, protects
established control boards and plans reflection/Double-Edged Sword OTKs.
Its opt-in callback reassesses the engine's actual legal attack-target offers
and cancels unprofitable attacks when permitted.

Opening references: [Game8](https://game8.jp/yugioh-masterduel/548939)
and [Konami](https://www.yugioh-card.com/japan/products/ttp1/).

```powershell
python WindBot/Tools/bot_tool.py build --configuration Release
python WindBot/Tools/bot_tool.py check --configuration Release --database DeckWorkshop/Data/standard/cards.cdb --deck WindBot/Decks/AI_Mikanko.ydk --registration Mikanko --output Artifacts/Mikanko/review/check
.\WindBot\Tools\Executors\Mikanko\Invoke-MikankoChecks.ps1 -BotExecutable WindBot/bin/Release/WindBot.exe -Database DeckWorkshop/Data/standard/cards.cdb -Deck WindBot/Decks/AI_Mikanko.ydk -OutputDirectory Artifacts/Mikanko/review/focused-checks
```

The continuation search compares Ohime's search and discard, Noble Twins' mill
and Set, and Hidden Armory's Equip access with and without the Normal Summon.
It models up to five follow-up steps from public state and tracked own card
counts. It checks Noble's shared once-per-turn limit, overlay cost, Extra Deck
lock, and the delayed availability of a newly Set Quick-Play. Water and Sword
account for an observed live Destroyer Phoenix Enforcer. The executor reevaluates
the actual offers after each chain. The search covers the core routes listed
above and uses the existing handlers for specialized lines such as Diviner.

For a native continuation check, use 64-bit Python 3.11+, a Debug build and a
matching MDPro4 server and Data folder. Start at the workspace root with a
fresh output directory. This Harpie example uses the bundled Diviner list.

```powershell
python WindBot/Tools/Executors/Mikanko/mikanko_continuation_native.py `
  --bot-exe WindBot/bin/Debug/WindBot.exe `
  --server D:/YourGame/MDPro4_Data/Plugins/x86_64/ygoserver.dll `
  --data-root D:/YourGame/Data --deck WindBot/Decks/AI_Mikanko.ydk `
  --harpie --output-dir Artifacts/Mikanko/review/harpie
```

For the post-Lightning Storm position, replace `--harpie` with
`--synthetic-storm` and choose another output directory. The private 40/15
fixture replaces two Ash Blossoms and Maxx "C" with Hidden Armory, Lightning
Storm and Nibiru. The playable deck stays unchanged. The receipt records the
source and staged deck hashes. To replay the original list instead, supply
that historic deck as `--deck` and omit both scenario flags.

Add `--respond` for the post-Storm opponent that actually chains DPE, and use
`--baseline path/to/Debug/WindBot.exe` to compare an older build. The setup
reconstructs the public position and ends the duel at the next End Phase if play
has not already terminated. In the verified response branch, the original build
discarded Noble and ended with an empty monster zone. The revised build kept
Noble, summoned Ha-Re with Fire Dance, revived the spent DPE disabled on the
opposing field, and reached zero opposing LP with Double-Edged Sword. In the
hold-response branch it equipped Hu-Li and took DPE with Reflection Rondo.
These are fixed-position results. The original HERO opening and its choices
remain outside the fixture.

In the Harpie replay, Cyber Slash can bounce an unprotected Water host in response
to a Spell/Trap effect. The revised executor checks that risk in its route and
target decisions, and can send N'tss with Nadir before committing the Equip
engine. The native fixture verifies Nadir before Water, removal of Cyber Slash
and the legal Ceremony summon of Ohime from the reconstructed position.

Development Arena evidence (2026-11-30): six randomized runs, 780 matches across
revisions. The final run recorded 110/150 match wins and 245/370 duel wins
against 30 decks, with no invalid attack-target, invalid card-selection, tick,
run, or Battle Phase loop warnings in the Mikanko logs. Sixteen target replans
and two intentional attack cancellations were logged. The current continuation
revision passed 102 focused checks. The
historical Arena runs predate this change.

## Recorded validation and Arena results

The loss-analysis update preserves all three deck lists. Voiceless now targets
live effects beneath graveyard chain links, coordinates Ash with an available
Droll against opening Gaia, and preserves the Skull/Lo core and direct attacks
when considering S:P. The previous three-match RDA/Swordsoul results lacked
usable decision traces; new diagnostic duels supplied the concrete findings.

The accepted combined build passes Debug/Release and C# 6 compilation, **70 focused
checks** (39 Voiceless, 31 Metalmorph), the 22 preserved import checks,
and all **nine native Voiceless combo/recovery scenarios**. Two paired interaction
fixtures also demonstrated the new Chixiao and Gaia responses; the RDA fixture
still lost after the corrected response. These establish behavior, not guaranteed
wins through every interruption.

The Arena comparison uses preserved revision `363f7eb` against candidate Debug
`8ff56a0c`, identical deck lists, the same database/scripts and frozen opponents.
The accepted build `7516a6ab` restores original Odion and promotes Voiceless to
`Normal`. Voiceless decision code differs from the measured candidate only in its
registration attribute; Metalmorph source is identical. Builds and all checks above
were rerun. The Arena runs retain their original binary identity.
RDA memory collection and decisions are disabled and verified in the traces.
Scores below are authoritative server **best-of-three match** wins-losses, not
individual duel counts.

| Executor | Opponent | Original W-L | Candidate W-L | Decision |
| --- | --- | --- | --- | --- |
| Voiceless | RDA | 12-8 | 15-5 | Accept fixes |
| Voiceless | Swordsoul | 9-11 | 12-8 | Accept fixes |
| Metalmorph | RDA | 0-6 | 1-5 | Accept fixes |
| Metalmorph | Swordsoul | 0-6 | 4-2 | Accept fixes |
| Odion | RDA | 0-6 | 0-6 | Retain original |
| Odion | Swordsoul | 9-11 | 2-18 | Retain original |

All **156 scored matches / 312 clients** completed with zero recorded flees, client
errors or forced client cleanup. Thirty-four diagnostic matches with evolving RDA
memory or a misnamed memory marker are excluded from this comparison.

Voiceless and Metalmorph improved in these samples. Odion's candidate fell from
9-11 to 2-18 against Swordsoul despite passing its prompt checks. Three controlled
opening pairs did not isolate a causal regression, and two pairs diverged in
unseeded Swordsoul choices before changed Odion actions. That uncertainty does not
justify promotion: the accepted source retains original Odion. Its existing
TY-PHON material-reservation policy and Metalmorph's willingness to tribute a
fresh Synchro interaction remain known tactical limits for separate testing.

Shuffled draws were not paired, the core RNG seed is unknown, and first-turn
choices were not forced. This no-deck-check pool and the sample sizes do not
establish a universal or legal-format win rate. RDA's broad removal boards and
repeated interruptions still beat supported Voiceless routes. The local comparison
uses task-owned loopback HTTP-to-CLI adapters because Windows rejected the normal
server's wildcard URL reservation; real frozen clients and SRVPro rankings are
used without changing Windows ACLs.

See the recorded inputs and results in [Voiceless provenance](../voiceless-provenance.json)
and [personal-executor provenance](../personal-executor-provenance.json).
The local archive is `Artifacts/WindBot/Archive/executor-review-20261102/`.

## Bakura / Destiny Board

`Deck=DestinyBoard` loads `Decks/AI_DestinyBoard.ydk`: the selected Bakura-focused
40-card Main / 15-card Extra Deck, using unrestricted/custom rules. It includes
three copies each of Pot of Greed and Graceful Charity, two Dark Lord Zorc
(`73320394`) and two Dark Necrofear, the Ruler of Demise (`90249148`). This list is not
legal under ordinary tournament banlists. The original Necrofear, Curse, both
Dark Spirits, Spirit Shield and full Board package retain the Bakura theme.

Prepare matching Standard data and check the executor from the workspace root.

```sh
python DeckWorkshop/prepare_runtime.py --output Artifacts/DestinyBoard/review/data
python WindBot/Tools/bot_tool.py build
python WindBot/Tools/bot_tool.py check --suite runtime --database Artifacts/DestinyBoard/review/data/locales/en-US/cards.cdb --deck WindBot/Decks/AI_DestinyBoard.ydk --registration DestinyBoard --output Artifacts/DestinyBoard/review/runtime-check
python WindBot/Tools/bot_tool.py check --suite destiny-board --database Artifacts/DestinyBoard/review/data/locales/en-US/cards.cdb --deck WindBot/Decks/AI_DestinyBoard.ydk --output Artifacts/DestinyBoard/review/decision-check
```

Use `python3` on Linux and follow the [Mono prerequisites](../README.md#build-and-check-on-windows-or-linux). Output directories
must be new. The bot and duel host must load the same prepared CDB. Load the
prepared `script.zip` on the host as well. If you have an older custom Bakura
list, replace both copies of the prerelease Ruler with `90249148`. Leave Dark
Lord Zorc at `73320394`. Skip the former Bakura expansion when preparing data.

For an explicitly configured compatible duel server, replace host/port/version
with its actual settings:

```sh
python WindBot/Tools/bot_tool.py run --database Artifacts/DestinyBoard/review/data/locales/en-US/cards.cdb --deck DestinyBoard --host 127.0.0.1 --port 7911 --debug
```

The deck uses a small synchronous RDA-style boundary between observations,
material/board evaluation, and the server's legal offers. It does not execute Lua
inside the client or predict a favorable die roll. Extra Deck evaluations share
a bounded deadline; each decision is reconsidered after actual moves and chains.

<details>
<summary>Destiny Board opening routes, recoveries and Extra Deck choices</summary>

Opening and recovery routes include:

- Tour Guide recruits Doomdog Octhros, then Cherubini sends Rhino. Octhros finds
  Ruler and Rhino sends another Fiend, establishing the three-Fiend GY threshold.
- Zorc discards itself and Rhino, searches Ruler, then Rhino supplies the third
  Fiend. Ruler's own summon counts these cards without banishing them.
- Dark Spirits and Muckraker revive legal Fiends. Original Necrofear cannot be
  revived before its proper summon; the new Ruler has a different restriction.
- Sentence advances missing later letters without consuming the naturally due
  I/N. Board's progress belongs to each Board instance, survives turn changes,
  and resets when that card leaves or is reset.
- Zorc's adverse die roll can destroy Ruler for its return/control/burn sequence,
  or select an immune Sanctuary message. Ruler needs an eligible opposing monster;
  Rhino and Cherubini protection can prevent intentional destruction.

The Extra Deck has purposes beyond simply summoning the largest available card:

| Card | Intended timing / role |
| --- | --- |
| Cherubini (2) | Early graveyard setup; use its mill before spending it as material. |
| Muckraker (2) | Revival with expendable discard; account for its Fiend-only lock and prohibition on Link material during its Link Summon turn. |
| Darius → Deus Machinex | Alternate two-Level-3 Fiend route; preserve Darius's battle opportunity when useful, then overlay. Machinex absorbs a monster; it does not negate that activation. |
| Dingirsu | Rank-8 non-targeting removal and destruction protection for Board. |
| Hope Harbinger | Rank-8 Spell interaction when holding bodies is less useful. |
| Dharc | Exploit an eligible opposing DARK monster in the GY. |
| Phoenix / Unicorn | Backrow destruction / broader shuffling with a worthwhile discard. |
| S:P Little Knight | Removal and temporary banishing; preserve useful direct attacks when its summon effect would forbid them. |
| Unchained Soul Rage Abominator | Opposing-turn disruption, potentially destroying Ruler for its follow-up trigger. |
| Unchained Abomination | Repeat destruction when the field presents useful targets. |
| Underworld Goddess | Remove an opposing monster through its legal material procedure when sufficient expendable effect monsters exist. |

Spirit Messages are protected from ordinary material, tribute, discard and
replacement preferences. Backrow/monster capacity, imminent Board wins, graveyard
fuel and retained interaction affect whether another summon is worthwhile.
A late A/L may be discarded to retain protection when Board remains accessible
and a retained Sentence or Mastery supplies a recovery route. The naturally due
letter and the fourth missing letter of an imminent win remain protected; the
choice also accounts for known negation and banishment effects. Phoenix keeps a
live Ruler recovery plan when its only payoff is probing unknown backrow.
Because the client does not observe the engine's pending-destruction flags,
Muckraker deliberately declines optional destruction replacement while message
monsters exist; Cherubini declines it while any Board/message exists. This avoids
accepting a replacement whose later mandatory payment might sacrifice the win
condition. Dingirsu's overlay-based destruction protection remains available.
Unrelated archetype branches with no supporting cards (such as Darius's Dark
Contract effect or Machinex's Pendulum setup) are intentionally declined.

</details>

Run reproducible native scenarios against the explicitly selected native host
using Debug builds (movement assertions need debug traces):

```sh
python WindBot/Tools/Executors/DestinyBoard/destiny_board_native_checks.py --bot-exe WindBot/bin/Debug/WindBot.exe --opponent-exe /path/to/frozen/WindBot.exe --data-root Artifacts/DestinyBoard/review/data --server /path/to/ygoserver.dll --deck WindBot/Decks/AI_DestinyBoard.ydk --output-dir Artifacts/DestinyBoard/review/native
```

On Linux, supply a compatible Linux native duel library in `--server` and Mono
on PATH (or pass `--mono /path/to/mono`). A Windows `ygoserver.dll` cannot run on
Linux. The recorded native scenarios were executed on Windows; the Mono launch
path has not been exercised in this workspace.

The native tool uses no-shuffle/no-deck-check fixture decks and records actual
opening hands and intermediate moves. Its core RNG seed is unknown. Focused
checks establish specified decisions, native scenarios establish those observed
routes, and Arena results measure only the recorded matchups. Exact validation
and source identities are recorded in `destiny-board-provenance.json`.

On 2026-12-27 the released Ruler migration passed isolated Debug and Release
builds, 63 focused checks and 10 native scenarios containing 66 assertions. These
include actual natural/accelerated Board wins, Muckraker revival and Fiend lock,
Darius into Machinex, four interruption cases, and Ruler control plus 1000 burn.
Windows runtime checks loaded the database, all 55 deck copies and registration.

<details>
<summary>November Arena results with the prerelease card</summary>

The November 2026 Arena comparison used the prerelease card. It completed 20
best-of-three matches per opponent for each version. The table shows match
wins and losses. The released ID migration did not repeat this comparison.

| Frozen opponent | Initial v7 | Final v8 |
| --- | --- | --- |
| TheCrimsonKing | 0-20 | 0-20 |
| Swordsoul | 0-20 | 0-20 |
| Odion | 3-17 | 2-18 |
| Metalmorph | 0-20 | 2-18 |

Both 80-match runs completed with zero client errors, nonzero exits, forced
cleanup or flees; all frozen runtime hashes remained unchanged. The final v8
policy retains protection when a late letter is recoverable and preserves a
live Ruler against speculative Phoenix removal; the 40/15 list is unchanged.
These results still show a weak matchup profile for this thematic deck. Unknown
core RNG, unpaired draws and only 20 matches per opponent do not establish a
reliable improvement or tournament strength. Pilot runs are excluded. Exact
inputs, observed first-player counts and separate evidence are in
[Destiny Board provenance](../destiny-board-provenance.json); detailed local logs
are under `Artifacts/DestinyBoard/destiny-board-implementation-20261102/`.

</details>

## Blue-Eyes 2025

`Deck=Blue-Eyes_2025` selects the 40 Main / 15 Extra / 14 Side list. PR #4 moved Blue-Eyes Tyrant Dragon into the starting Extra Deck and one copy of Spirit with Eyes of Blue to the Side Deck. The current launcher lists it at `AI_LV5` after the [Solo review](#solo-level-review). [Deck](../Decks/AI_Blue-Eyes_2025.ydk) · [Executor](../Game/AI/Decks/Blue-Eyes_2025Executor.cs)

Spirit tributes itself for cost, so a full row at activation can still produce a legal summon. At resolution it chooses among the offered Blue-Eyes monsters. It can revive a Normal Blue-Eyes from the Graveyard to save a hand copy. For an Effect Monster such as Jet Dragon, summoning from the hand preserves its effects and ability to attack. Tyrant Dragon ranks the offered settable Traps and can prefer interruption when True Light is already on the field. [Spirit script](../../DeckWorkshop/Data/standard/scripts/c42097666.lua) · [Tyrant Dragon script](../../DeckWorkshop/Data/standard/scripts/c11443677.lua)

```powershell
python WindBot/Tools/bot_tool.py check --suite be-2025 --configuration Release --database DeckWorkshop/Data/standard/cards.cdb --deck WindBot/Decks/AI_Blue-Eyes_2025.ydk --output Artifacts/Blue-Eyes_2025/check
```

The merged binary passed 6 of 11 focused cases. The repaired Debug and Release executors passed all 11. [Blue-Eyes_2025 harness](../Tools/Executors/Blue-Eyes_2025/Blue-Eyes_2025Checks.cs)

## Shaddoll 2025 executor

`Deck=Shaddoll_2025` selects a 40 Main / 15 Extra / 9 Side list. Its game-one Extra Deck contains El Shaddoll Anoyatyllis. El Shaddoll Grysta and the Link Monster Shaddoll Construct are in the Side Deck. Tohushaddoll Grysta is a different card with a different role in the Lev route. [List](../Decks/AI_Shaddoll_2025.ydk) · [Executor](../Game/AI/Decks/Shaddoll_2025Executor.cs) · [Focused harness](../Tools/Executors/Shaddoll_2025/Shaddoll_2025Checks.cs)

### Run the checks

```powershell
python WindBot/Tools/bot_tool.py build --configuration Release
python WindBot/Tools/bot_tool.py check --suite runtime --configuration Release --database DeckWorkshop/Data/standard/cards.cdb --deck WindBot/Decks/AI_Shaddoll_2025.ydk --registration Shaddoll_2025 --output Artifacts/Shaddoll_2025/review/runtime
python WindBot/Tools/bot_tool.py check --suite shaddoll-2025 --configuration Release --database DeckWorkshop/Data/standard/cards.cdb --deck WindBot/Decks/AI_Shaddoll_2025.ydk --output Artifacts/Shaddoll_2025/review/focused
```

The first check verifies SQLite, the card IDs and the compiled registration. The second exercises the executor through synthetic choices and callbacks. Read its `report.json` for individual decisions, failures and the state reached by the Lev fixture. A shuffled match can end before the bot sees the opening that a fixed-hand fixture tests.

### Routes covered by the review

| Decision | What to look for in a replay |
| --- | --- |
| Lev starter | Which monster Lev sends from the Extra Deck, whether Meshachrer gets its search before being tributed, and whether Construct and Hedgehog leave a legal reveal for Void. |
| Fusion setup | The offered Fusion target, the actual materials selected, and whether the bot keeps a defensive Fusion or Schism for the opponent's turn. |
| Opponent interaction | The timing of Winda, which face-up card Apkallone can still negate after resolution, and whether Squamata and Wendikuruhu retain a usable flip effect. |
| Recovery | Which continuation remains after a search is negated, a material leaves play, or a Fusion target is unavailable. |

Tournament provenance for this exact list is unconfirmed. The deck database entry and strategy profile document related Shaddoll builds, and the Belen result used a different shell. The deck's scripts and the host's actual offers determine legal play. [Konami deck database](https://www.db.yugioh-card.com/yugiohdb/member_deck.action?cgid=417886d4321be901de816ca475c25137&dno=6&request_locale=en) · [TW03 profile](https://ygorganization.com/cdp_shaddolltw03/) · [Belen result](https://ygoprodeck.com/tournament/belen-wcq-regional-5175) · [Lev combo](https://www.masterduelmeta.com/combo/6a6d325cb3d5c9618637712e) · [Shaddoll guide](https://www.masterduelmeta.com/articles/guides/shaddoll-pancakes)

### Shaddoll control and recovery · 2026-12-27

[PR #11](https://github.com/ElderLich/SKYNET/pull/11) by DaruKani
(`505148d9`) revises the Lev, Void and Meshachrer openings. At resolution,
Schism checks the offered Fusions and materials again. With a spare DARK
material and another Shaddoll in the Graveyard, it can establish Winda
without banishing Wendikuruhu’s last face-down Flip monster.

The original checks passed 84 of 87 on the imported executor. The updated
fixtures distinguish a spare pair from a board where the last Flip is the
only DARK material. They also give Apkallone a live effect to negate and
exercise Faimena’s Fusion prompt only after accepting the activation and
paying its discard. A lone Blue-Eyes White Dragon has no effect to negate.

The focused command above passed all 91 checks in both Debug and Release
using the refreshed Standard database. The suite also checks Faimena’s
last defensive window before battle and Dragon’s target after a revealed
set card returns to unknown. These are synthetic client-state tests.

### Checks after the PR #4 review

Using the same deck, Standard database and 85 original checks, the earlier PR revision `8282a5e6` passed 84 and the merged version (`31f3c5ee`) passed 58. The repaired executor and fixtures pass all 85 plus two new negative cases. The changes cover Schism's prompt, Granguignol's requirement for Cartesia plus a LIGHT or DARK monster, legal material setups and chain-end cleanup. The executor retains the newer material, battle and flip-control decisions.

In a two-seat, fixed-order native comparison against the same frozen Blue-Eyes_2025, the merged and repaired Shaddoll builds each went 2–0. A separate two-seat compatibility check with repaired Blue-Eyes_2025 against frozen Shaddoll went 0–2. All six duels completed. The core RNG seed was unavailable.

With **shuffling enabled**, both Shaddoll versions played 20 individual duels against the same frozen Blue-Eyes_2025, ten in each room seat. The engine, scripts, database and both deck files had identical hashes across versions. All 40 duels completed without a retry.

| Shaddoll version | Room seat 0 | Room seat 1 | Total wins–losses |
| --- | ---: | ---: | ---: |
| Merged (`31f3c5ee`) | 1–9 | 5–5 | 6–14 |
| Repaired | 2–8 | 5–5 | 7–13 |

The one-duel difference is too small to establish a strength change. Both versions lost more often than they won against this opponent. These figures count native duels. The Arena reports below count best-of-three matches where indicated.

### Historical match reports

The contributor recorded these runs across several deck lists and executor revisions. Counts labeled “Arena” are match results. Counts from client traces are individual duels. Compare each figure only with its recorded deck, opponents and version. Statements about the “current” or “next” policy below describe the revision under discussion.

<details>
<summary>Read the original run IDs, results and replay observations</summary>

Broad challenge run `77fa0384-9f9f-46b7-9172-9548647d0fe3` completed 183
single-match Arena entries across 61 Standard opponents with no recorded
disconnects. Shaddoll_2025 went 66-117 (36.1%); excluding the three mirror
entries it went 64-116 (35.6%). Its trace tree contains 874 captures, 873 of
them complete. After normalizing the older writer's mislabeled card callbacks,
the analyzer recovers 22,939 selection rows instead of reporting zero. The same
evidence found 20 accepted Faimena activations, all on the bot's own turn; 15
ended in losses, and several selected Granguignol without creating immediate
control. That correlation motivated preserving Faimena for a verified
opponent-turn Winda or Apkallone line. It does not prove the policy will improve
the next randomized sample, so this update is committed before any new Arena
run.

Arena run `517f9b9a-61be-43c8-ba7f-30055724bbb7` used the current 40/15/9 list
and completed three Normal-level matches against `Lightsworn`: Shaddoll_2025 won
2–1, all three results were observed and the Shaddoll client recorded no
disconnects. This is a functional regression sample, not an estimate of matchup
win rate or competitive strength.

Scheduler-fix run `da97e47f-5c46-447e-b3c8-578b3024fd51` expanded the smoke
matrix to 30 Normal-level games before the temporary Grysta/Anoyatyllis Extra Deck swap.
Shaddoll_2025 went 1–4 against Blue-Eyes, 0–5 against Chaos-MAX, 2–3 against Dark
Magician, 2–3 against Mathmech, 5–0 against Salamangreat and 4–1 against Sky
Striker, with no Shaddoll disconnects. The later run
`2e3b4c81-d8d1-4d16-a3ba-7be06f03d567` completed another 18 observed games:
0–3 Blue-Eyes, 0–3 Chaos-MAX, 0–3 Dark Magician, 3–0 Mathmech, 0–3
Salamangreat and 1–2 Sky Striker, again with no Shaddoll disconnects, but used
the mistaken El Shaddoll Grysta game-one swap and is superseded by the restored
list. These
results show that the launch/runtime path is stable and that the combo scheduler
regression is covered, but they also show unresolved matchup weakness and high
small-sample variance; they are not evidence of competitive strength.

Combo-Sheet correction run `1e840c39-f0bb-4f82-8836-20e200ae7c44` used the
restored game-one Extra Deck and the executor that records Wendikuruhu, Ariel,
Squamata, El Shaddoll Fusion and Schism correctly. It completed one Normal-level
game each against Blue-Eyes, Dark Magician and Sky Striker: Shaddoll_2025 went
0–3 with zero disconnects. This older run predated structured per-action traces,
so it proves runtime completion only and does not show that Lev was drawn or that
the deterministic combo occurred.

Quick-Fusion chain-guard run `7c0cdc0b-b92d-4eb5-b6ea-d12f3f9ac91b`
completed one Normal-level game against Lightsworn: Shaddoll_2025 won 1–0 with
zero disconnects. This confirms the corrected build completed a real Lua-backed
duel; the exact logged Void opening remains covered by the deterministic
chain-lifecycle regression.

Final trace-backed validation run `7875ea0c-30ed-4f08-82f4-40d398a38cae`
completed three Normal-level Arena match entries against Blue-Eyes with no
Shaddoll disconnects. Arena recorded three match wins, representing eight
underlying duels (6–2). The shuffled sample contained one opening Lev route and
that trace selected Apkallone, Squamata, Tohushaddoll Grysta, Meshachrer, Void,
Construct, Hedgehog, Wendi and Schism in order. Across the run, the analyzer also
observed the complete prepared control shell (Wendikuruhu, Ariel, revived
Squamata, Schism and recovered El Shaddoll Fusion) in a real Lua-backed duel.
This small successful sample verifies execution and traceability, not an expected
Blue-Eyes win rate.

Completed run `f07d557f-7b67-4927-98c7-366eb2005067` recorded 486 underlying
duels across 200 Arena entries. Shaddoll_2025 went 325–161 by duel and 151–49 by
Arena result. The two weak Arena matchups were Blue-Eyes at 3–17 and Orcust at
8–12. The prepared control shell was observed in 46 duels and went 40–6; with El
Shaddoll Fusion also observed it went 37–4. This supports preserving the core Lev
route while correcting its response policy rather than replacing the route.

Against the bundled legacy Blue-Eyes bot, Shaddoll_2025 went 12–34 by individual
duel. Twenty-three of the 34 losses showed Number 38: Hope Harbinger Dragon
Titanic Galaxy and twenty-one showed Blue-Eyes Spirit Dragon. The list also uses
cards outside current tournament legality because Arena deck checks are disabled.
The traces exposed three correctable policies: set Schism fired before the first
opposing Special Summon, Schism kept selecting Winda while a LIGHT spell negate
remained face-up, and Ariel valued generic grave bodies above live Orcust/Dragon
recursion. Timing, legal material counting, adaptive Schism targets and grave
priorities now have focused regressions. This run predates those corrections and
is not a post-fix win-rate result.

Completed post-timing run `3d471151-ffb4-4bad-89e7-446ea571169a` recorded 488
underlying duels across 200 Arena entries. Shaddoll_2025 went 313–175 by duel and
140–60 by Arena result. Blue-Eyes improved from the preceding run's 3–17 Arena
result to 12–8 and Orcust finished 10–10, but Dark Magician fell from 15–5 to
5–15; Rank V finished 14–6 and Salamangreat 17–3. The Dark Magician losses
exposed Dark Magical Circle in 30 of 33 duels, Dark Magician in 29, Eternal Soul
in 28 and Magician Navigation in 24. Rank V losses exposed Tiras in 11 of 22
duels and Cyber Dragon Infinity in nine. Those public observations now drive a
capability-based correction instead of a matchup-name switch: visible repeatable
control can open the delayed Schism window; Apkallone is preferred against live
negate, removal, recursion or protection engines; and Dragon/Ariel score field
and grave capabilities before card-specific fallbacks. These changes have
compiled callback regressions. The completed run remains diagnosis, not proof of
improvement.

Capability-policy run `800a8951-99d7-4ec8-8fbf-c078d7f7f88a` is the first
post-change Arena evidence. It recorded 477 completed underlying duels across 200
Arena entries: 292–185 by duel and 130–70 by Arena result, down from 70% to 65%
by Arena result. Blue-Eyes regressed from 12–8 to 2–18, while Dark Magician
improved from 5–15 to 11–9; Rank V was 12–8, Orcust 10–10 and Salamangreat 15–5.
The prepared control shell remained strong when reached (33–9, or 28–7 when El
Shaddoll Fusion was also observed), but it appeared in 42 duels instead of 49,
and opening Lev fell from 175 to 141 observations. That draw mix explains part
of the aggregate movement, not the Blue-Eyes collapse. Source and trace review
found that the first capability parser treated repeatable removal on a face-up
monster as a one-shot effect; Blue-Eyes Alternative White Dragon therefore fell
below the live-engine threshold after the older name-specific score was removed.
It also allowed Schism to consume the floodgate branch before a ready El Shaddoll
Fusion could establish Apkallone. The parser now recognizes once-per-turn
monster interaction as a repeatable permanent capability, and the prepared
control shell gives El Shaddoll Fusion the first answer to such a threat while
retaining Schism for Winda. The focused compiled regression covers that exact
decision. No Arena run has been made after this correction, so the change is not
yet a win-rate claim.

Completed run `6751fceb-69b3-43d3-80fe-b5e11ec335e6` recorded 464 completed
underlying duel traces across 200 single-match Arena entries: 306–158 by duel
trace and 140–60 by Arena result. The Arena matchup results were Blue-Eyes 2–18,
Dark Magician 6–14, Orcust 12–8, Salamangreat 14–6, Lightsworn 15–5, Rank V
16–4, Toadally Awesome 16–4, Dragunity 19–1, MathMech 20–0 and Mokey Mokey King
20–0. The prepared control shell was still positive globally at 39–10 in 49
observations, but it went only 1–7 against Blue-Eyes. Opening Lev went 4–17
against Blue-Eyes, and a first-turn Winda went 0–7 there; against Dark Magician,
first-turn Winda went 2–10.

Trace order exposed the timing defect rather than a missing combo route. El
Shaddoll Fusion was firing on resolving one-shot setup Spells such as Trade-In,
The Melody of Awakening Dragon, Cards of Consonance, Dragon Shrine, Pot of
Desires and Upstart Goblin. Apkallone's summon trigger begins only after that
chain resolves, when those Normal Spells are already in the GY, so the bot spent
El Fusion and its materials without negating the effect and before Blue-Eyes
Alternative White Dragon, Hope Harbinger, Dark Magical Circle or Eternal Soul
became the real target. Opponent-turn Fusion timing now distinguishes transient
chain cards from persistent face-up threats, preserves Schism for Winda, and
retains a no-Schism Winda fallback. The compiled suite covers Trade-In versus
Dark Magical Circle, the prepared Alternative branch and the fallback after an
opposing Special Summon. No Arena run has been made after this timing correction.

Completed run `551ef82e-ec51-4d57-a15d-9c6b3808d932` recorded 476 completed
underlying duel traces across 200 single-match Arena entries: 316–160 by duel
trace and 142–58 by Arena result (71%). The Arena matchup results were Blue-Eyes
6–14, Orcust 10–10, Rank V 12–8, Dark Magician 13–7, Salamangreat 14–6,
Toadally Awesome 15–5, Lightsworn 16–4, MathMech 17–3, Dragunity 19–1 and Mokey
Mokey King 20–0. The prepared control shell went 40–6, or 39–5 when El Shaddoll
Fusion was also observed, and opening Lev went 117–43. This confirms that the
core route remained productive after the one-shot Spell timing fix.

The next run, `81781204-441c-473d-82f4-cf14da400c61`, exposed that the first
summon-denial correction was itself incomplete. It recorded 475 completed
Shaddoll duel traces and fell from 316–160 to 295–180. Blue-Eyes fell from 20–30
to 13–35 by duel trace and Dark Magician from 29–18 to 16–32, while Orcust
improved from 24–26 to 34–17. Schism activations increased from 417 to 457 and
El Shaddoll Fusion activations fell from 71 to 57, confirming that the new rule
was consuming too many response windows rather than improving the core combo.

The trace order supplies the rules-level cause. In a Blue-Eyes loss, Alternative
White Dragon was Special Summoned, Schism then made Winda, and Blue-Eyes White
Dragon was still Special Summoned afterward. Winda only limits summons made
while it is face-up; making it after the first summon does not retroactively
consume the opponent's permitted summon. The corrected policy now establishes
Winda before the first summon whenever Schism has a legal Shaddoll plus DARK
material pair. The deterministic Lev route also leaves revived Squamata
face-down so a live Wendikuruhu keeps its position-change interaction. If the
first summon has already happened, Schism removes the visible material with a
same-Attribute Fusion instead: Construct for a LIGHT
Alternative or Rank V extender, and Winda for a DARK material that Schism can
also send. Dark Magical Circle still routes to El Fusion/Apkallone. The compiled
regressions cover all of these branches and prove that the recorded Lev board's
Wendikuruhu effect is legally activatable.

The later targeted Blue-Eyes run
`7b1fc6be-ab7a-49f7-a85e-6a673554d165` recorded 245 completed underlying duels
across 100 Arena entries and went 85–160. Blue-Eyes Spirit Dragon appeared in
147 duels; Shaddoll won 28 of those (19.0%) versus 57 of 98 without Spirit
(58.2%). Number 38: Hope Harbinger appeared in 149 duels; Shaddoll won 20
(13.4%) versus 65 of 96 without it (67.7%). The Spirit chain-order regression
had no practical opportunity in this sample: no captured Shaddoll chain choice
contained multiple simultaneous own Graveyard triggers while a live Spirit was
already face-up. First-end observations instead showed Schism set in 185 duels,
but the prior policy required the complete Wendikuruhu/Flip shell before making
Winda ahead of the first opposing summon. The executor now uses any legal
Schism-to-Winda material pair for that pre-summon lock and preserves the last
face-down Flip body for Wendikuruhu. This correction has focused compiled
coverage but has not yet been rerun in Arena.

</details>
