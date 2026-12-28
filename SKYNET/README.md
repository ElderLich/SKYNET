# SKYNET

<img src="Branding/skynet-logo.png" width="160" align="right" alt="SKYNET project logo">

SKYNET is an experimental duel bot. It scores legal moves offered by the server, reuses supported effects across decks and skips unfamiliar optional effects. Training is off by default.

[Choose a player](#choose-a-player) · [Install into MDPro4](#install-into-mdpro4) · [Training](#can-it-teach-itself) · [Compare in Arena](../Arena/README.md#configure-a-skynet-comparison) · [Workspace](../README.md)

## Build and run

Run all commands on this page from **`SKYNET/`**. Use Visual Studio Developer PowerShell with the .NET Framework 4.8 targeting pack. The Python tools require Python 3.11 or later.

```powershell
msbuild Skynet.sln /p:Configuration=Release /p:Platform="Any CPU"
.\bin\Release\SKYNET.exe --help
```

MSBuild puts the executable and its resources in **`SKYNET/bin/Release/`** even when you build from the workspace root. The help command works offline.

To play, open a room on a compatible duel host. This example uses the Vanguard deck and [bundled Standard database](../DeckWorkshop/README.md#included-data-and-provenance). Match the database and protocol version to the host.

```powershell
.\bin\Release\SKYNET.exe Agent=skynet "DeckFile=Decks/AI_Skynet.ydk" `
  "DbPath=../DeckWorkshop/Data/standard/cards.cdb" Host=127.0.0.1 Port=7911 `
  PolicyTraining=false Explain=true
```

Each process joins one room. Use `HostInfo` for the password, `Version` for the protocol and `Name` for your display name. `Explain=true` prints the general policy's ranked choices and reasons. [Runtime options](Program.cs)

## Choose a player

| Player | Deck to try | What to expect |
| --- | --- | --- |
| `Agent=skynet` | [Vanguard](Decks/AI_Skynet.ydk), [Swordsoul](Decks/AI_SkynetSwordsoul.ydk), [Chimera](Decks/AI_SkynetChimera.ydk) | One shared policy with reviewed staples, selected Swordsoul Synchro routes and Chimera Fusion routes. It reassesses available resources after interruptions. |
| `Agent=skynet` | [Sky Striker 2026](../WindBot/Decks/AI_SkyStriker2026.ydk) | [Sky Striker battle routes](Research/PolicyNotes.md#sky-striker-battle-routes) activate when the tracked starting deck contains Raye and Linkage. |
| `Agent=expert-oldschool` | [OldSchool](Decks/AI_ExpertOldSchool.ydk) | A small, frozen deck executor for integration comparisons. |
| `Agent=expert-swordsoul` | [Swordsoul–Tenyi](Decks/AI_ExpertSwordsoul.ydk) | A reviewed full-deck executor with its own action, selection and lifecycle logic. |

Change `DeckFile` with `Agent`. Both experts reject training and model overrides. To write your own deck executor, follow the [WindBot guide](../WindBot/Guides/ExecutorAuthoring.md). [Supported effects](Research/PolicyNotes.md#bootstrap-card-coverage) · [Expert review receipts](Catalog/expert-baselines.json)

### Run Sky Striker

From `SKYNET/`, use the Release build above with an open local room and a matching English MDPro4 database. Adjust the installation path, version and port for your host. Only the deck list comes from WindBot.

```powershell
$game = 'D:/Games/MDPro4'
$deck = (Resolve-Path ../WindBot/Decks/AI_SkyStriker2026.ydk).Path
.\bin\Release\SKYNET.exe Agent=skynet Name=SkyStrikerAI "DeckFile=$deck" `
  "DbPath=$game/Data/locales/en-US/cards.cdb" Host=127.0.0.1 Port=7911 `
  Version=4962 PolicyTraining=false Explain=true
```

For offline checks, use 64-bit Windows Python 3.11+, a compatible native server, `Data/script.zip` and `Data/locales/en-US/cards.cdb` from the same installation. Build both Debug clients from `SKYNET/` and choose fresh output directories on each run.

```powershell
msbuild Skynet.sln /p:Configuration=Debug /p:Platform="Any CPU"
msbuild ../WindBot/WindBot.sln /p:Configuration=Debug /p:Platform="Any CPU"
$game = 'D:/Games/MDPro4'
$inputs = @('--skynet','bin/Debug/SKYNET.exe','--windbot','../WindBot/bin/Debug/WindBot.exe',
  '--deck','../WindBot/Decks/AI_SkyStriker2026.ydk','--data-root',"$game/Data",
  '--server',"$game/MDPro4_Data/Plugins/x86_64/ygoserver.dll")
python Tools/Skynet/sky_striker_checks.py @inputs --output ../Artifacts/sky-cases
python Tools/Skynet/sky_striker_checks.py @inputs --pairs 3 --order-seed 20261219 --output ../Artifacts/sky-pairs
```

The first command checks 12 fixed turn sequences in detailed Debug logs. Add `--cases zero-wall roze-linkage swords` to focus on removal, recovery and attack locks. The second swaps players across pairs of main deck orders against WindBot's `SkyStriker2026`. A completed loss counts as a completed protocol run. Inspect `report.json` for results, input hashes and failed checks. Both modes use isolated rooms with deck checks and host shuffling off. The order seed controls Python's shuffle only. The native duel RNG is unknown. Neither mode trains a model.

### Train Sky Striker separately

[SkyLab route training](Tools/Skynet/sky_routes.py) follows the V9 Game8
openings and explores alternate continuations from real server offers.
[Read the trial results and limitations](Research/PolicyNotes.md#sky-striker-route-search).
Use Windows x64, Python 3.11+ with SQLite, NTFS, .NET Framework 4.8 and the
matching native game files listed above. From Developer PowerShell in
`SKYNET/`, run the following commands.

```powershell
msbuild Skynet.sln /p:Configuration=Debug /p:Platform="Any CPU"
msbuild Skynet.sln /p:Configuration=Release /p:Platform="Any CPU"
msbuild ../WindBot/WindBot.sln /p:Configuration=Debug /p:Platform="Any CPU"
python Tools/Skynet/test_sky_lab.py
python Tools/Skynet/test_sky_routes.py
$env:MDPRO4_ROOT = 'D:\Games\MDPro4'
.\Tools\Skynet\Run-SkyLab.cmd
```

The launcher checks 12 reference scenarios. The 11 second-seat examples
supply the turn-two demonstrations. Six rounds against eight training decks
use up to five additional duels per hand. A verified turn-two kill stops
expansion. A separate comparison uses 40 new hands against four other
decks. Each run creates a new `../Artifacts/sky-routes-*` folder. The
launcher defaults to `D:\Games\MDPro4` and runs up to six rooms at once.
Pass `--include <earlier collection directory>` once per additional collection
to refit with past hands. The launcher never installs a checkpoint.

For individual stages from `SKYNET/`, use the `$inputs` array in
[Run Sky Striker](#run-sky-striker). Choose fresh output paths. Python room
commands default to the same installation. Pass `--data` and `--server` for
another location. Preserve the builds, scripts, opponent lists and English
database between stages.

```powershell
$lab = 'Tools/Skynet/sky_routes.py'
python Tools/Skynet/sky_striker_checks.py @inputs --routes --output ../Artifacts/route-ref
python $lab collect --output ../Artifacts/routes-a --rounds 6 --budget 4 --order-seed 6230816
python $lab collect --output ../Artifacts/routes-b --rounds 5 --budget 5 --order-seed 16329060
$history = @('--collection','../Artifacts/routes-b','--include','../Artifacts/routes-a')
python $lab train @history --teacher ../Artifacts/route-ref --output ../Artifacts/candidate.json
python $lab replay @history --model ../Artifacts/candidate.json --output ../Artifacts/route-replay
python $lab evaluate --model ../Artifacts/candidate.json --output ../Artifacts/route-eval --eval-rounds 20 --order-seed 38457420
python Tools/Skynet/sky_striker_checks.py @inputs --sky-model ../Artifacts/candidate.json --output ../Artifacts/route-check
```

The offline fit reads the completed files without contacting the duel host. Omitting `--teacher` skips demonstration
protection. The `replay` command repeats newly discovered training kills with
the model frozen. Keep these results separate from the held-out evaluation.
Inspect `candidate.routes.csv` for each sequence. A star marks a changed
decision, and `aligned=False` marks a divergent training prefix excluded
from the fit. The optional `candidate.rules.csv` contains supported shared
rules. Check `evaluation/summary.json` and `evaluation/routes.csv` for frozen
results. Partial runs cannot train. Check `rejected/` for any failed duel.

To try a specific model, open a local version 4962 room on port 7911. Drag
its JSON onto `Tools/Skynet/Play-SkyLab.cmd` or run the following command.
Have SKYNET play second. Append `--check` to check paths without connecting.

```powershell
.\Tools\Skynet\Play-SkyLab.cmd ..\Artifacts\candidate.json
```

The launcher explicitly passes `SkyModel` for frozen play. Ordinary SKYNET
ignores the candidate. General training, general policy models and expert
mode cannot be combined with SkyLab. The original single-decision tool
`sky_lab.py` and its models remain available. Their episodes are incompatible
with route training.

For legacy Sky Striker roster reports, compare the same opponent, round and
order seeds using the diagnostic command. It creates no training examples.

```powershell
python Tools/Skynet/sky_lab.py audit --old ../Artifacts/sky-levels-861f61f9/report.json --new ../Artifacts/v9-final-base/report.json --output ../Artifacts/sky-audit
```

## Can it teach itself?

The general policy can adjust **nine weights** that rank supported moves. New effects, material choices and prompt handling still need code and tests.

1. **Collect completed duels.** Start one process per room. Give each deck and opponent pairing a stable `PolicyGroup`. Use one source model and enough distinct groups for both training and holdout. Interrupted duels supply no training outcome.

   ```powershell
   .\bin\Release\SKYNET.exe "DbPath=../DeckWorkshop/Data/standard/cards.cdb" `
     "DeckFile=Decks/AI_Skynet.ydk" Host=127.0.0.1 Port=7911 `
     PolicyTraining=true PolicyData=Training PolicySeed=42 PolicyGroup=vanguard-vs-dragon
   ```

2. **Train a candidate offline.** The trainer checks the policy revision and source model, then excludes held-out groups. Choose a new filename on a drive that supports hard links.

   ```powershell
   python Tools/Skynet/train.py --episodes Training --output Models/local/candidate-001.json
   ```

3. **Play fresh, frozen matches.** Set `PolicyTraining=false`. Compare the original model with `PolicyModel=Models/local/candidate-001.json` across both seats using the same deck and opponents. Save the results in a CSV and summarize them.

   ```powershell
   python Tools/Skynet/evaluate.py ../Artifacts/SKYNET/evaluation/results.csv
   ```

Use columns `model,opponent,seed,seat,result,matchId`, seats `0` or `1`, and results `win`, `loss` or `draw`. If the duel core's seed is unknown, leave it empty and supply a unique `matchId`. `PolicySeed` controls the bot's own sampling. Promotion is manual. [Trainer](Tools/Skynet/train.py) · [Evaluator](Tools/Skynet/evaluate.py) · [Recorded comparisons](Research/PolicyNotes.md#recorded-arena-comparisons)

## Install into MDPro4

Use a Windows game build with the [SKYNET Solo adapter](Tools/Skynet/SoloSelector.Skynet.cs) already integrated. After building Release, select the game directory explicitly.

```powershell
.\Tools\Skynet\Install-MDPro4.ps1 -GameRoot 'D:/YourGame' -Configuration Release
```

The [installer](Tools/Skynet/Install-MDPro4.ps1) copies the runtime and a hash manifest into `Data/Skynet/`. In Solo, select **ocgcore → SKYNET** and choose the opponent's deck. The game uses its locale database and disables training.

## Verify a change

Run the Debug build as well as Release, then check the offline tools.

```powershell
msbuild Skynet.sln /p:Configuration=Debug /p:Platform="Any CPU"
python Tools/Skynet/test_learning.py
python Tools/Skynet/test_ygo_agent_inspection.py
python Tools/Skynet/test_ygo_agent_shadow.py
python Tools/Skynet/test_demonstrations.py
```

For a fixed-order smoke test, supply a compatible Windows server DLL, matching data and a new run directory. This checks duel completion. Use fresh shuffled matches for strength comparisons. Callers of `native_smoke.run_duel` can pass `shuffle=True` on the argument object to enable host shuffling. The smoke command keeps its fixed-order default. The [Sky Striker exam](../WindBot/Guides/DeckReference.md#shuffled-sky-striker-exam) uses the shuffled mode.

```powershell
python Tools/Skynet/native_smoke.py `
  --server 'D:/YourGame/Assets/Plugins/Windows/ygoserver.dll' `
  --data-root 'D:/YourGame/Data' --bot-exe bin/Release/SKYNET.exe `
  --deck Decks/AI_Skynet.ydk --opponent-deck Decks/AI_Skynet.ydk `
  --games 2 --output-dir ../Artifacts/SKYNET/smoke-01
```

## Source and research

| Area | Where to look |
| --- | --- |
| Legal offers, policy scores and prompt ownership | [Decision adapter](Game/SkynetDecisionAdapter.cs) · [Strategy](Game/AI/Strategy/) · [Experts](Game/AI/Experts/) |
| Demonstrations and observation encoding | [Shadow capture](Game/AI/Shadow/) · [Learning tools](Tools/Skynet/) · [Pinned YGO Agent research](Research/ygo-agent/README.md) |
| Measured results, unsupported effects and future work | [Policy notes and experiment records](Research/PolicyNotes.md) · [Executor source catalog](Catalog/executor-sources.json) |
| Contribution rules and attribution | [Contributor guide](AGENTS.md) · [WindBot/YGOSharp license](LICENSE) · [YGO Agent upstream receipt](Research/ygo-agent/UPSTREAM.json) · [Arena upstream receipt](../Arena/UPSTREAM.json) |

SKYNET retains the WindBot/YGOSharp transport attribution. Third-party imports retain their own notices. The owner supplied the SKYNET branding. The bundled card databases and Lua snapshots have separate provenance. [Data origins](../DeckWorkshop/README.md#included-data-and-provenance)
