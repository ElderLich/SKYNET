"""Run fixed-opening Bakura routes with the real native duel host.

These no-shuffle/no-deck-check fixtures establish observed script-backed routes,
not tournament legality or competitive strength. The native core RNG is unknown.
Use a Debug WindBot build: assertions require its own/public movement log.
Non-Windows .exe clients require Mono and an explicitly supplied native duel
library built for that operating system; the Windows DLL cannot run on Linux.
"""
import argparse
from collections import Counter
from contextlib import closing
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import sqlite3
import sys
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
import fixture_deck

GUIDE, RHINO, OCTHROS = 10802915, 81035362, 58616392
RULER, ZORC, NECROFEAR = 90249148, 73320394, 31829185
BOARD, SANCTUARY, SENTENCE, SHIELD = 94212438, 16625614, 40771118, 8324284
MASTERY, JUDGMENT = 14386013, 41420027
KA, WAVE, CAMOUFLAGE, CHARITY = 100280001, 100280007, 100280008, 79571449
MALICE, PRISON = 87988305, 70342110
BANISHMENT, REBORN, CURSE, RULER_PRINT = 51993760, 83764718, 14509651, 90249149
DOUBLE_SUMMON, FROSTOSAURUS = 43422537, 6631034
FOOLISH, GOLEM = 81439173, 83104731
FIRE, BOUNDER, PHOENIX = 46918794, 2851070, 2857636
CYBER_DRAGON, RAGE, MARSHMALLON = 70095154, 21419436, 31305911
POT, ABOMINATION, DARK_ROOM = 55144522, 29479265, 85562745
ARMOR, CYLINDER = 56120475, 62279055
OJAMA_TRIO, OJAMA_TOKEN = 29843091, 29843092
CHERUBINI, MUCKRAKER = 58699500, 71607202
DARIUS, MACHINEX = 51497409, 46593546
MESSAGES = (31893528, 67287533, 94772232, 30170981)
ASH, VEILER, IMPERM, DROLL = 14558127, 97268402, 10045474, 94145021
CROW, CALLED, SANGAN, RAZEN = 24508238, 24224830, 26202165, 29302858
WARWOLF, SWORDS, MIRROR_FORCE = 69247929, 72302403, 44095762


def backrow_cases(filler):
    # Standard has a third Board in place of the otherwise idle Wave.
    return (
        {"name": "judgment", "hand": [JUDGMENT, BOARD, *MESSAGES[:3]], "route": "backrow",
         "draws": [MESSAGES[3], BOARD, filler], "opponent_cards": [GOLEM] * 40},
        {"name": "board", "hand": [BOARD, JUDGMENT, *MESSAGES[:3]], "route": "backrow",
         "draws": [MESSAGES[3], BOARD, filler], "opponent_cards": [GOLEM] * 40},
        {"name": "t7-sentence", "hand": [BOARD, *MESSAGES], "route": "late-sentence",
         "draws": [BOARD, filler, SENTENCE], "opponent_cards": [GOLEM] * 6},
    )


def burn_case(name, opponent_cards, second_ruler=False):
    if second_ruler:
        hand = [CHARITY, CHARITY, KA, REBORN, BOARD]
        draws = [RULER_PRINT, RULER_PRINT, SANCTUARY, MESSAGES[0], CURSE, NECROFEAR, MESSAGES[1]]
    else:
        hand = [CHARITY, REBORN, BOARD, MASTERY, SANCTUARY]
        draws = [RHINO, CURSE, NECROFEAR, MESSAGES[0]]
    route = "bounder" if BOUNDER in opponent_cards else "muckraker-wave"
    return {"name": name, "hand": hand, "draws": draws, "route": route, "second": True,
            "opponent_policy": "Burn", "opponent_cards": opponent_cards}


def ruler_trap_case(name, trap, early=False, shield=True):
    # Moving both Trap draws a turn earlier changes the opponent's remaining
    # life from 3600 to 5800. Ruler's two attacks deal 4400.
    before = 6 if early else 7
    order = [CAMOUFLAGE, BOARD] if early else [BOARD, CAMOUFLAGE]
    draws = [RULER_PRINT, RULER_PRINT, SHIELD if shield else MESSAGES[0], JUDGMENT, WAVE,
             *order, OCTHROS if shield else MESSAGES[3]]
    return {"name": name, "hand": [POT, CHARITY, BOARD, SANCTUARY, REBORN], "route": "direct-dodge",
            "draws": draws, "early": early, "counter": None if early else SHIELD if shield and trap == ARMOR else JUDGMENT,
            "opponent_policy": "Burn" if trap == CYLINDER else "OldSchool",
            "opponent_cards": [GOLEM] * before + [trap] + [GOLEM] * (39 - before)}


SCENARIOS = (
    {"name": "tour-guide-ruler", "hand": [GUIDE, BOARD, SANCTUARY, SHIELD, JUDGMENT],
     "route": "tour-guide", "draws": [SHIELD]},
    {"name": "zorc-rhino-ruler", "hand": [ZORC, RHINO, BOARD, SANCTUARY, SENTENCE],
     "route": "zorc-rhino", "draws": [SHIELD]},
    {"name": "board-natural-win", "hand": [BOARD, SANCTUARY, *MESSAGES[:3]],
     "route": "board", "draws": [SHIELD, SHIELD, JUDGMENT, BOARD], "passive": True},
    {"name": "sentence-accelerated-win", "hand": [BOARD, SANCTUARY, SENTENCE, *MESSAGES[:2]],
     "route": "sentence", "draws": [SENTENCE, SHIELD, SHIELD, JUDGMENT], "passive": True},
    {"name": "ash-two-starters", "hand": [GUIDE, ZORC, RHINO, BOARD, SANCTUARY],
     "route": "interruption", "draws": [SHIELD], "interruption": ASH},
    {"name": "veiler-two-starters", "hand": [GUIDE, ZORC, RHINO, BOARD, SANCTUARY],
     "route": "interruption", "draws": [SHIELD], "interruption": VEILER},
    {"name": "imperm-two-starters", "hand": [GUIDE, ZORC, RHINO, BOARD, SANCTUARY],
     "route": "interruption", "draws": [SHIELD], "interruption": IMPERM},
    {"name": "droll-two-starters", "hand": [GUIDE, ZORC, RHINO, BOARD, SANCTUARY],
     "route": "interruption", "draws": [SHIELD], "interruption": DROLL},
    {"name": "darius-machinex", "hand": [GUIDE, RHINO, RHINO, *MESSAGES[:2]],
     "route": "rank-three", "draws": [SHIELD]},
    {"name": "ruler-destroy-control-burn", "hand": [ZORC, RHINO, BOARD, SANCTUARY, SENTENCE],
     "route": "ruler-destroy", "draws": [SHIELD, SHIELD, JUDGMENT], "opponent_card": MIRROR_FORCE},
    {"name": "ka-octhros-wave", "hand": [KA, OCTHROS, BOARD, SANCTUARY, MESSAGES[0]],
     "route": "ka-starter", "starter": OCTHROS, "draws": [MESSAGES[1]]},
    {"name": "ka-rhino-wave", "hand": [KA, RHINO, BOARD, SANCTUARY, MESSAGES[0]],
     "route": "ka-starter", "starter": RHINO, "draws": [MESSAGES[1]]},
    {"name": "ka-ash", "hand": [KA, OCTHROS, BOARD, SANCTUARY, MESSAGES[0]],
     "route": "ka-ash", "interruption": ASH, "draws": [MESSAGES[1]]},
    {"name": "zorc-ka", "hand": [ZORC, MALICE, BOARD, SANCTUARY, SENTENCE],
     "route": "ka-search", "starter": ZORC, "second": True, "draws": [MESSAGES[0]]},
    {"name": "mastery-ka", "hand": [MASTERY, MALICE, BOARD, SANCTUARY, SENTENCE],
     "route": "ka-search", "starter": MASTERY, "second": True, "draws": [MESSAGES[0]]},
    {"name": "octhros-ka", "hand": [GUIDE, BOARD, SANCTUARY, SHIELD, MESSAGES[0]],
     "route": "ka-search", "starter": OCTHROS, "second": True, "draws": [MESSAGES[1]]},
    {"name": "charity-wave-ka", "hand": [CHARITY, KA, WAVE, BOARD, SANCTUARY],
     "route": "wave-revive", "draws": list(MESSAGES[:3])},
    {"name": "wave-pop", "hand": [CHARITY, KA, WAVE, BOARD, SANCTUARY],
     "route": "wave-pop", "second": True, "draws": [SHIELD, *MESSAGES[:3]]},
    {"name": "wave-preserve", "hand": [CHARITY, KA, WAVE, BOARD, SANCTUARY],
     "route": "wave-preserve", "second": True, "draws": list(MESSAGES)},
    {"name": "camouflage-recycle", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "recycle", "draws": [BOARD, MESSAGES[0], SANCTUARY]},
    {"name": "camouflage-replace", "hand": [KA, WAVE, CAMOUFLAGE, CHARITY, BOARD],
     "route": "replace", "draws": [SANCTUARY, *MESSAGES[:3]], "opponent_card": MIRROR_FORCE},
    {"name": "camouflage-prison", "hand": [KA, WAVE, CAMOUFLAGE, CHARITY, BOARD],
     "route": "dodge", "draws": [SANCTUARY, *MESSAGES[:3]], "opponent_card": PRISON},
    {"name": "wave-crow", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "wave-crow", "draws": [BOARD, MESSAGES[0], SANCTUARY], "interruption": CROW,
     "opponent_policy": "Monarch"},
    {"name": "wave-crow-no-camo", "hand": [CHARITY, KA, WAVE, BOARD, SANCTUARY],
     "route": "wave-crow", "draws": list(MESSAGES[:3]), "interruption": CROW,
     "opponent_policy": "Monarch"},
    {"name": "wave-ash", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "wave-ash", "draws": [BOARD, MESSAGES[0], SANCTUARY], "interruption": ASH},
    {"name": "crow-field", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "wave-field", "draws": [BOARD, MESSAGES[0], SANCTUARY, SHIELD], "second": True,
     "opponent_policy": "Monarch", "opponent_card": SANGAN, "interruption": CROW},
    {"name": "clean-field", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "wave-field", "draws": [BOARD, MESSAGES[0], SANCTUARY, SHIELD], "second": True,
     "opponent_policy": "Monarch", "opponent_card": SANGAN},
    {"name": "called-soul", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "wave-field", "draws": [BOARD, MESSAGES[0], SANCTUARY, SHIELD], "second": True,
     "opponent_policy": "VanquishSoul", "opponent_card": RAZEN, "interruption": CALLED},
    {"name": "malice-crow", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "malice-rescue", "draws": [BOARD, MALICE, SANCTUARY],
     "opponent_policy": "Monarch", "interruption": CROW},
    {"name": "malice-called", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "malice-rescue", "draws": [BOARD, MALICE, SANCTUARY, SHIELD], "second": True,
     "opponent_policy": "Swordsoul", "interruption": CALLED},
    {"name": "malice-clean", "hand": [CHARITY, KA, WAVE, MASTERY, CAMOUFLAGE],
     "route": "recycle", "draws": [BOARD, MALICE, SANCTUARY], "opponent_policy": "Monarch"},
    {"name": "malice-ka", "hand": [CHARITY, CHARITY, MALICE, BOARD, SANCTUARY],
     "route": "spirit-refresh", "draws": [SHIELD, *MESSAGES[:2], KA, KA, CAMOUFLAGE],
     "opponent_card": DOUBLE_SUMMON},
    {"name": "banish-ka", "hand": [CHARITY, CHARITY, BANISHMENT, *MESSAGES[:2]],
     "route": "spirit-refresh", "draws": [SHIELD, *MESSAGES[2:], KA, KA, CAMOUFLAGE],
     "opponent_card": WARWOLF},
    {"name": "ruler-compact", "hand": [CHARITY, REBORN, BOARD, MASTERY, SANCTUARY],
     "route": "ruler-finish", "draws": [RHINO, CURSE, NECROFEAR, MESSAGES[0]],
     "opponent_card": WARWOLF, "second": True},
    {"name": "frost", "hand": [CHARITY, CHARITY, BANISHMENT, *MESSAGES[:2]],
     "route": "ruler-battle", "draws": [SHIELD, *MESSAGES[2:], RULER_PRINT, RULER_PRINT, BOARD],
     "opponent_cards": [DOUBLE_SUMMON, FROSTOSAURUS]},
    *backrow_cases(WAVE),
    {"name": "sanctuary", "hand": [BOARD, SANCTUARY, JUDGMENT, SHIELD, RHINO], "route": "sanctuary-room",
     "draws": [WAVE, CAMOUFLAGE, OCTHROS], "opponent_cards": [GOLEM] * 40},
    {"name": "space", "hand": [BOARD, SANCTUARY, JUDGMENT, SHIELD, RHINO], "route": "sanctuary-room",
     "draws": [WAVE, BOARD, OCTHROS], "opponent_cards": [GOLEM] * 40},
    {"name": "mixed", "hand": [BOARD, *MESSAGES], "route": "mixed",
     "draws": [BOARD, SANCTUARY, SENTENCE], "opponent_cards": [GOLEM] * 40},
    burn_case("swords", [SWORDS, FIRE, BOUNDER]),
    burn_case("no-swords", [FIRE, BOUNDER]),
    burn_case("other-ruler", [SWORDS, FIRE, BOUNDER], second_ruler=True),
    burn_case("free-ruler", [FIRE, BOUNDER], second_ruler=True),
    {"name": "cyber", "hand": [CHARITY, KA, WAVE, BOARD, SANCTUARY], "route": "rage",
     "draws": [*MESSAGES[:3], GUIDE, GUIDE], "opponent_policy": "Monarch",
     "opponent_cards": [CROW, *([WARWOLF] * 6), CYBER_DRAGON]},
    {"name": "vanilla", "hand": [CHARITY, KA, WAVE, BOARD, SANCTUARY], "route": "rage",
     "draws": [*MESSAGES[:3], GUIDE, GUIDE], "opponent_policy": "Monarch", "opponent_cards": [CROW]},
    {"name": "golem", "hand": [CHARITY, CHARITY, BANISHMENT, *MESSAGES[:2]], "route": "curse",
     "draws": [SHIELD, *MESSAGES[2:], CURSE, NECROFEAR, BOARD, BOARD, WAVE, CAMOUFLAGE],
     "opponent_cards": [DOUBLE_SUMMON, GOLEM, SWORDS, WARWOLF, WARWOLF, WARWOLF, DOUBLE_SUMMON]},
    {"name": "warwolf", "hand": [CHARITY, CHARITY, BANISHMENT, *MESSAGES[:2]], "route": "curse",
     "draws": [SHIELD, *MESSAGES[2:], CURSE, NECROFEAR, BOARD, BOARD, WAVE, CAMOUFLAGE],
     "opponent_cards": [DOUBLE_SUMMON, SWORDS]},
    burn_case("full", [SWORDS, BOUNDER]),
    burn_case("mallow", [FIRE, FIRE, FIRE, MARSHMALLON], second_ruler=True),
    {"name": "ka-refresh", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY],
     "route": "attack-refresh", "draws": list(MESSAGES[:2]), "opponent_policy": "Burn", "opponent_cards": [FIRE] * 4},
    {"name": "no-camo", "hand": [KA, OCTHROS, MESSAGES[3], BOARD, SANCTUARY],
     "route": "attack-refresh", "draws": list(MESSAGES[:2]), "opponent_policy": "Burn", "opponent_cards": [FIRE] * 4},
    {"name": "ka-poke", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY],
     "route": "attack-refresh", "draws": list(MESSAGES[:2]), "opponent_policy": "Burn", "opponent_cards": [FIRE] * 3},
    {"name": "ka-denied", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY], "route": "attack-refresh",
     "draws": list(MESSAGES[:2]), "opponent_policy": "Burn", "opponent_cards": [FIRE, FIRE, FIRE, FIRE, SWORDS]},
    burn_case("two", [FIRE, FIRE, MARSHMALLON], second_ruler=True),
    {"name": "ka-spirit", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY], "route": "attack-refresh",
     "draws": [BANISHMENT, *MESSAGES[:2]], "opponent_policy": "Burn", "opponent_cards": [FIRE] * 4},
    {"name": "ka-malice", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY], "route": "attack-refresh",
     "draws": [MALICE, *MESSAGES[:2]], "opponent_policy": "Burn", "opponent_cards": [FIRE] * 4},
    {"name": "abomination-800", "hand": [GUIDE, BOARD, SHIELD, MESSAGES[0], SANCTUARY],
     "route": "abomination", "draws": [POT, GUIDE, SHIELD, *MESSAGES[1:3]], "opponent_policy": "Burn",
     "opponent_cards": [DARK_ROOM, FIRE, FIRE, WARWOLF, WARWOLF, WARWOLF, BOUNDER]},
    {"name": "abomination-1300", "hand": [GUIDE, BOARD, SHIELD, MESSAGES[0], SANCTUARY],
     "route": "abomination", "draws": [POT, GUIDE, SHIELD, *MESSAGES[1:3]], "opponent_policy": "Burn",
     "opponent_cards": [DARK_ROOM, FIRE, WARWOLF, WARWOLF, WARWOLF, WARWOLF, BOUNDER]},
    {"name": "ka-prison", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY],
     "route": "direct-dodge", "draws": list(MESSAGES[:2]), "opponent_cards": [PRISON] + [GOLEM] * 39},
    {"name": "ka-armor", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY],
     "route": "direct-dodge", "draws": list(MESSAGES[:2]), "opponent_cards": [ARMOR] + [GOLEM] * 39},
    {"name": "ka-cylinder", "hand": [KA, OCTHROS, CAMOUFLAGE, BOARD, SANCTUARY],
     "route": "direct-dodge", "draws": list(MESSAGES[:2]), "opponent_policy": "Burn",
     "opponent_cards": [FIRE] * 4 + [CYLINDER] + [GOLEM] * 35},
    {"name": "ruler-free", "hand": [POT, CHARITY, BOARD, SANCTUARY, REBORN], "route": "direct-dodge",
     "draws": [RULER_PRINT, RULER_PRINT, SHIELD, JUDGMENT, WAVE, BOARD, CAMOUFLAGE, OCTHROS],
     "opponent_cards": [GOLEM] * 40},
    {"name": "ruler-prison-dodge", "hand": [POT, CHARITY, BOARD, SANCTUARY, REBORN], "route": "direct-dodge",
     "draws": [RULER_PRINT, RULER_PRINT, SHIELD, SHIELD, MESSAGES[3], BOARD, CAMOUFLAGE, SANCTUARY],
     "opponent_cards": [GOLEM] * 7 + [PRISON] + [GOLEM] * 32},
    {"name": "ojama-full", "hand": [POT, KA, OCTHROS, CAMOUFLAGE, BOARD], "route": "ojama",
     "draws": [SANCTUARY, SHIELD, *MESSAGES[:3]], "opponent_policy": "Burn",
     "opponent_cards": [OJAMA_TRIO, MARSHMALLON] + [GOLEM] * 38},
    {"name": "ojama-free", "hand": [POT, KA, OCTHROS, CAMOUFLAGE, BOARD], "route": "ojama",
     "draws": [SANCTUARY, MESSAGES[3], *MESSAGES[:3]], "opponent_policy": "Burn",
     "opponent_cards": [OJAMA_TRIO, MARSHMALLON] + [GOLEM] * 38},
    ruler_trap_case("ruler-prison", PRISON),
    ruler_trap_case("ruler-armor", ARMOR),
    ruler_trap_case("ruler-cylinder", CYLINDER),
    ruler_trap_case("ruler-armor-no-shield", ARMOR, shield=False),
    ruler_trap_case("early-prison", PRISON, early=True),
    ruler_trap_case("early-armor", ARMOR, early=True),
)

# Some Ka searches begin with a hand shared by both lists, so checking the
# opening cards alone would run unsupported searches against the Standard deck.
SHARED_ROUTES = {"tour-guide", "zorc-rhino", "board", "sentence", "interruption",
                 "rank-three", "ruler-destroy", "ruler-battle", "mixed", "abomination"}
STANDARD_SCENARIOS = tuple(case for case in SCENARIOS if case["route"] in SHARED_ROUTES) + (
    *backrow_cases(BOARD),
    {"name": "standard-foolish", "hand": [FOOLISH, REBORN, BOARD, SANCTUARY, MESSAGES[0]],
     "route": "foolish", "draws": [], "opponent_card": WARWOLF},
    {"name": "standard-ash", "hand": [FOOLISH, REBORN, BOARD, SANCTUARY, MESSAGES[0]],
     "route": "foolish", "draws": [], "interruption": ASH},
    {"name": "standard-called", "hand": [FOOLISH, REBORN, BOARD, SANCTUARY, MESSAGES[0]],
     "route": "foolish", "draws": [MESSAGES[1]], "second": True,
     "interruption": CALLED, "opponent_policy": "Swordsoul"},
    {"name": "standard-rhinos", "hand": [FOOLISH, REBORN, BOARD, RHINO, RHINO],
     "route": "foolish", "draws": [], "opponent_card": WARWOLF},
    {"name": "standard-frost", "hand": [FOOLISH, BANISHMENT, BOARD, *MESSAGES[:2]],
     "route": "ruler-battle", "draws": [], "opponent_cards": [DOUBLE_SUMMON, FROSTOSAURUS]},
)


def scenarios_for_deck(main):
    support = {KA, WAVE, CAMOUFLAGE}.intersection(main)
    if not support and FOOLISH in main:
        return STANDARD_SCENARIOS
    if len(support) == 3:
        return SCENARIOS
    raise ValueError("Expected the DestinyBoard main or Standard deck")


def digest(path):
    hasher = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            hasher.update(block)
    return hasher.hexdigest()


def inspect_log(path, names, scenario):
    lines = [re.sub(r"^\[[^\]]+\] ", "", line)
             for line in path.read_text(encoding="utf-8", errors="replace").splitlines()]
    checks, moves, activations, snapshots = [], [], [], []
    cleared = []
    turn = 0
    field = Counter()

    def check(name, condition):
        checks.append({"name": name, "passed": bool(condition)})

    begin = lines.index("*********Bot Hand*********") if "*********Bot Hand*********" in lines else -1
    end = lines.index("*********Bot Spell*********", begin) if begin >= 0 else -1
    check("exact opening hand observed", begin >= 0 and end >= 0
          and Counter(lines[begin + 1:end]) == Counter(names[code] for code in scenario["hand"]))
    for index, line in enumerate(lines):
        if line == "(Go to Draw)":
            turn += 1
        if line == "(1 's " + names[WARWOLF] + " from MonsterZone move to Grave)":
            cleared.append((index, turn))
        match = re.fullmatch(r"\(0 's (.+) from (\w+) move to (\w+)\)", line)
        if match:
            name, origin, destination = match.groups()
            moves.append((index, turn, name, origin, destination))
            if origin in ("MonsterZone", "SpellZone"):
                field[(name, origin)] -= 1
            if destination in ("MonsterZone", "SpellZone"):
                field[(name, destination)] += 1
            snapshots.append((index, turn, field.copy()))
        match = re.fullmatch(r"\(([01]) 's (.+) activate effect from (\w+)\)", line)
        if match:
            activations.append((index, turn, *match.groups()))

    def moved(code, origin, destination, by_turn=1):
        return any(t <= by_turn and name == names[code] and before == origin and after == destination
                   for _, t, name, before, after in moves)

    def activated(code, player="0", by_turn=1):
        return any(t <= by_turn and owner == player and name == names[code]
                   for _, t, owner, name, _ in activations)

    own_turn = 2 if scenario.get("second") else 1
    if own_turn == 2:
        check("Bakura went second", "DestinyBoard turn=1 player=1 first=False" in lines)

    def first_move(code, origin, destination, by_turn=own_turn, after_index=-1):
        return next((i for i, t, name, before, after in moves if t <= by_turn and i > after_index
                     and name == names[code] and before == origin and after == destination), -1)

    def first_effect(code, source, player="0", by_turn=own_turn, after_index=-1):
        return next((i for i, t, owner, name, location in activations if t <= by_turn and i > after_index
                     and owner == player and name == names[code] and location == source), -1)

    bounds = [i for i, line in enumerate(lines) if line == "(Go to Draw)"] + [len(lines)]

    def turn_event(event, number=2, after_index=-1):
        if turn < number:
            return -1
        start = max(bounds[number - 1], after_index + 1)
        return next((i for i in range(start, bounds[number]) if lines[i] == event), -1)

    def enemy_lp(remaining, number=2):
        return turn_event("(1 got damage , LifePoint left = " + str(remaining) + ")", number)

    route = scenario["route"]
    if FOOLISH in scenario["hand"]:
        spell = first_effect(FOOLISH, "SpellZone")
        resolved = first_move(FOOLISH, "SpellZone", "Grave")
        rhino = first_move(RHINO, "Deck", "Grave")
        ruler = first_move(RULER, "Deck", "Grave")
        revived = first_move(RULER, "Grave", "MonsterZone")
        interrupt = scenario.get("interruption")
        check("Foolish Burial activated before Board was set",
              0 <= spell < resolved < first_move(BOARD, "Hand", "SpellZone"))
        if interrupt == ASH:
            check("Ash stopped Foolish without a phantom mill or Ruler revival",
                  0 <= spell < first_effect(ASH, "Hand", "1") < resolved
                  and not any(t <= own_turn and src == "Deck" and dst == "Grave"
                              for _, t, _, src, dst in moves) and revived < 0)
        elif scenario["hand"].count(RHINO) == 2:
            check("With both Rhinos drawn, Foolish sent Ruler directly", 0 <= spell < ruler < resolved)
        else:
            trigger = first_effect(RHINO, "Grave")
            check("Foolish sent Rhino and Rhino triggered separately", 0 <= spell < rhino < resolved < trigger)
            if interrupt == CALLED:
                check("Called removed Rhino before any Ruler mill or Reborn commitment",
                      0 <= trigger < first_effect(CALLED, "SpellZone", "1") < first_move(RHINO, "Grave", "Removed")
                      and ruler < 0 and first_effect(REBORN, "SpellZone") < 0)
            else:
                check("Rhino sent Ruler to the GY", 0 <= trigger < ruler)
        if not interrupt and REBORN in scenario["hand"]:
            check("Monster Reborn revived Ruler on turn one", 0 <= ruler < first_effect(REBORN, "SpellZone") < revived)
        if SANCTUARY in scenario["hand"]:
            check("Sanctuary preserved the first letter after the Foolish line",
                  0 <= resolved < first_move(MESSAGES[0], "Hand", "MonsterZone", own_turn + 1))
    if route == "tour-guide":
        check("Tour Guide recruited Octhros on turn one", moved(OCTHROS, "Deck", "MonsterZone"))
        check("Cherubini Link Summoned on turn one", moved(CHERUBINI, "Extra", "MonsterZone"))
        check("Octhros sent from field to GY", moved(OCTHROS, "MonsterZone", "Grave"))
        check("Rhino sent from deck to GY", moved(RHINO, "Deck", "Grave"))
        check("Ruler searched to hand", moved(RULER, "Deck", "Hand"))
        check("Ruler summoned from hand on turn one", moved(RULER, "Hand", "MonsterZone"))
        check("Muckraker Link Summoned after the GY setup", moved(MUCKRAKER, "Extra", "MonsterZone"))
        check("Muckraker revived Ruler on turn one", moved(RULER, "Grave", "MonsterZone"))
        muckraker_at = next((i for i, t, owner, n, _ in activations
                            if t == 1 and owner == "0" and n == names[MUCKRAKER]), None)
        # These are all non-Fiends in the supplied Extra Deck. The check observes
        # the actual route after the revival resolves; it does not test legality
        # by fabricating an illegal offer to the live client.
        non_fiend_extra = {names[c] for c in (CHERUBINI, 8264361, 93854893, 63767246, 29301450)}
        check("no non-Fiend Extra summon after Muckraker revival", muckraker_at is not None
              and not any(i > muckraker_at and t == 1 and n in non_fiend_extra
                          and origin == "Extra" and target == "MonsterZone"
                          for i, t, n, origin, target in moves))
    elif route == "zorc-rhino":
        check("Zorc discarded from hand", moved(ZORC, "Hand", "Grave"))
        check("Rhino discarded from hand", moved(RHINO, "Hand", "Grave"))
        check("Rhino activated its GY effect", activated(RHINO))
        check("Ruler searched to hand", moved(RULER, "Deck", "Hand"))
        check("Ruler summoned from hand on turn one", moved(RULER, "Hand", "MonsterZone"))
    elif route == "ka-starter":
        starter = scenario["starter"]
        normal = first_move(starter, "Hand", "MonsterZone")
        pop = first_move(starter, "MonsterZone", "Grave")
        summon = first_move(KA, "Hand", "MonsterZone")
        check("Ka destroyed its own starter before entering play",
              0 <= normal < first_effect(KA, "Hand") < pop < summon)
        payoff = first_move(RULER, "Deck", "Hand") if starter == OCTHROS else first_move(MALICE, "Deck", "Grave")
        check("Starter searched Ruler or sent Malice after destruction", 0 <= pop < first_effect(starter, "Grave") < payoff)
        check("Ka searched and set Spiral Wave on turn one", 0 <= summon < first_effect(KA, "MonsterZone")
              < first_move(WAVE, "Deck", "Hand") < first_move(WAVE, "Hand", "SpellZone"))
        wipe = first_effect(WAVE, "SpellZone", by_turn=2)
        spent = first_move(WAVE, "SpellZone", "Grave", 2)
        check("Spiral Wave cleared Swords on turn two", 0 <= first_effect(SWORDS, "SpellZone", "1", 2) < wipe < spent
              and "(1 's " + names[SWORDS] + " from SpellZone move to Grave)"
              in lines[wipe:spent])
    elif route == "ka-ash":
        check("Ash answered Ka and left Octhros's Ruler search intact",
              0 <= first_move(KA, "Hand", "MonsterZone") < first_effect(OCTHROS, "Grave")
              < first_effect(KA, "MonsterZone") < first_effect(ASH, "Hand", "1") < first_move(RULER, "Deck", "Hand"))
        check("No Trap was added after Ash", not any(moved(code, "Deck", "Hand") for code in (WAVE, CAMOUFLAGE)))
        check("Sanctuary and Board still placed I", moved(MESSAGES[0], "Hand", "MonsterZone", 2))
    elif route == "ka-search":
        starter = scenario["starter"]
        search = first_move(KA, "Deck", "Hand")
        if starter == OCTHROS:
            check("Octhros searched Ka after becoming Link Material",
                  0 <= first_move(OCTHROS, "Deck", "MonsterZone") < first_move(OCTHROS, "MonsterZone", "Grave")
                  < first_move(CHERUBINI, "Extra", "MonsterZone") < first_effect(OCTHROS, "Grave") < search)
            check("Muckraker used recovered Malice to revive Ka and kept Wave",
                  0 <= first_move(WAVE, "Deck", "Hand") < first_move(MALICE, "Grave", "Hand")
                  < first_effect(MUCKRAKER, "MonsterZone") < first_move(MALICE, "Hand", "Grave")
                  < first_move(KA, "Grave", "MonsterZone") < first_move(WAVE, "Hand", "SpellZone"))
        else:
            check("Starter discarded Malice to access Ka",
                  0 <= first_effect(starter, "Hand" if starter == ZORC else "SpellZone")
                  < first_move(MALICE, "Hand", "Grave") < search)
        effect = first_effect(KA, "Hand")
        summon = first_move(KA, "Hand", "MonsterZone")
        check("Ka destroyed the opposing Warwolf before entering play",
              0 <= search < effect and any(effect < i < summon and t == 2 for i, t in cleared))
        check("Ka searched and set Spiral Wave on turn two", 0 <= summon < first_effect(KA, "MonsterZone")
              < first_move(WAVE, "Deck", "Hand") < first_move(WAVE, "Hand", "SpellZone"))
    elif route == "wave-crow":
        banish = first_move(WAVE, "Grave", "Removed")
        crow = first_effect(CROW, "Hand", "1")
        removed = first_move(KA, "Grave", "Removed")
        target = "(Grave 's " + names[KA] + " become target)"
        check("Wave banished itself for Ka and Crow targeted that Ka",
              0 <= first_move(KA, "Hand", "Grave") < first_effect(WAVE, "Grave") < banish < crow < removed
              and target in lines[banish:crow] and target in lines[crow:removed])
        if CAMOUFLAGE in scenario["hand"]:
            check("Camouflage paid with Wave before Crow removed Ka",
                  0 <= first_move(CAMOUFLAGE, "Hand", "Grave") < banish < crow
                  < first_effect(CAMOUFLAGE, "Grave") < first_move(WAVE, "Removed", "Deck")
                  < first_move(CAMOUFLAGE, "Grave", "SpellZone") < removed)
        else:
            check("Without Camouflage the paid Wave stayed banished",
                  banish >= 0 and not any(i > banish and t <= own_turn and name == names[WAVE]
                                          for i, t, name, _, _ in moves))
        check("No revival, discard, destruction or Trap search followed the lost target",
              removed >= 0 and not moved(KA, "Grave", "MonsterZone", own_turn)
              and not activated(KA, by_turn=own_turn)
              and not any(i > removed and t <= own_turn and before == "Hand" and after == "Grave"
                          for i, t, _, before, after in moves)
              and not any(i > removed and t <= own_turn for i, t in cleared)
              and not any(moved(code, "Deck", "Hand", own_turn) for code in (WAVE, CAMOUFLAGE)))
        check("Board and Sanctuary still placed I",
              0 <= removed < first_move(BOARD, "Hand", "SpellZone")
              < first_move(MESSAGES[0], "Hand", "MonsterZone", own_turn + 1))
    elif route == "wave-ash":
        check("Ash stopped Charity before either engine card was discarded",
              0 <= first_effect(CHARITY, "SpellZone") < first_effect(ASH, "Hand", "1")
              < first_move(CHARITY, "SpellZone", "Grave") and not moved(KA, "Hand", "Grave"))
        check("Mastery discarded Wave to recover the Board line",
              0 <= first_effect(MASTERY, "SpellZone") < first_move(WAVE, "Hand", "Grave")
              < first_move(BOARD, "Deck", "Hand") < first_move(BOARD, "Hand", "SpellZone")
              < first_move(MESSAGES[0], "Deck", "SpellZone", 2))
        check("No Wave revival without Ka in the graveyard", not activated(WAVE))
    elif route in ("wave-field", "malice-rescue"):
        banish = first_move(WAVE, "Grave", "Removed")
        camo = first_effect(CAMOUFLAGE, "Grave")
        paid = first_move(WAVE, "Removed", "Deck")
        reset = first_move(CAMOUFLAGE, "Grave", "SpellZone")
        removed = first_move(KA, "Grave", "Removed")
        revival = first_move(KA, "Grave", "MonsterZone")
        interruption = scenario.get("interruption")
        check("Mastery prepared Camouflage and Wave paid for its revival",
              0 <= first_effect(MASTERY, "SpellZone") < first_move(CAMOUFLAGE, "Hand", "Grave")
              < first_effect(WAVE, "Grave") < banish < camo < paid < reset)
        if interruption:
            response = first_effect(interruption, "Hand" if interruption == CROW else "SpellZone", "1")
            target = "(Grave 's " + names[KA] + " become target)"
            check("The opponent targeted Wave's Ka before Camouflage activated",
                  0 <= banish < response < camo and target in lines[banish:response] and target in lines[response:camo])
        if route == "malice-rescue":
            rescue = first_effect(MALICE, "Hand")
            check("Malice responded before Camouflage and saved Ka",
                  0 <= response < rescue < first_move(MALICE, "Hand", "Grave") < camo < reset < revival
                  and target in lines[rescue:camo] and removed == -1)
            check("The disabled revival spent no search or optional Wave discard",
                  not activated(KA, by_turn=own_turn) and not moved(WAVE, "Deck", "Hand", own_turn)
                  and not any(i > revival and t <= own_turn and origin == "Hand" and dest == "Grave"
                              for i, t, _, origin, dest in moves))
            following = own_turn + 1
            sent = first_move(KA, "MonsterZone", "Grave", following)
            check("Camouflage refreshed Ka and retrieved Wave on the following turn",
                  0 <= revival < first_effect(CAMOUFLAGE, "SpellZone", by_turn=following)
                  < sent < first_move(KA, "Grave", "MonsterZone", following, sent)
                  < first_effect(KA, "MonsterZone", by_turn=following) < first_move(WAVE, "Deck", "Hand", following))
        else:
            check("Mastery found the other Ka before Wave", 0 <= first_move(KA, "Deck", "Hand") < banish)
            if interruption:
                # Crow leaves the other copy live. Called suppresses the name through turn three.
                recovery = 4 if interruption == CALLED else 2
                action = first_effect(KA, "Hand", by_turn=recovery)
                summon = first_move(KA, "Hand", "MonsterZone", recovery)
                check("The failed Wave preserved Shield and made no search",
                      0 <= reset < removed < action and revival == -1 and not moved(SHIELD, "Hand", "Grave", 2)
                      and moved(SHIELD, "Hand", "SpellZone", 2)
                      and first_effect(KA, "MonsterZone", by_turn=recovery) > summon)
                if interruption == CALLED:
                    check("Called held the second Ka until turn four", not activated(KA, by_turn=3))
                # A set monster's identity is checked only after its public move to the GY.
                check("The hand Ka removed the opposing monster and searched the returned Wave",
                      0 <= action < summon < first_effect(KA, "MonsterZone", by_turn=recovery)
                      < first_move(WAVE, "Deck", "Hand", recovery)
                      and "(1 's " + names[scenario["opponent_card"]] + " from MonsterZone move to Grave)"
                      in lines[action:summon])
            else:
                discard = first_move(SHIELD, "Hand", "Grave")
                search = first_effect(KA, "MonsterZone")
                check("Wave revived Ka, discarded Shield and cleared the monster before Ka searched",
                      0 <= reset < revival < discard < search < first_move(WAVE, "Deck", "Hand")
                      and "(1 's " + names[SANGAN] + " from MonsterZone move to Grave)" in lines[discard:search])
    elif route in ("wave-revive", "wave-pop", "wave-preserve", "recycle", "replace", "dodge"):
        charity = first_effect(CHARITY, "SpellZone")
        banish = first_move(WAVE, "Grave", "Removed")
        revival = first_move(KA, "Grave", "MonsterZone")
        check("Charity discarded both Ka and Wave before Wave paid its cost",
              0 <= charity < first_move(KA, "Hand", "Grave") < banish
              and charity < first_move(WAVE, "Hand", "Grave") < banish)
        check("Wave banished itself and revived Ka on the first playable turn",
              0 <= first_effect(WAVE, "Grave") < banish < revival)
        if route in ("wave-revive", "wave-pop", "wave-preserve"):
            trigger = first_effect(KA, "MonsterZone")
            check("Revived Ka searched the other Trap and set it",
                  0 <= revival < trigger < first_move(CAMOUFLAGE, "Deck", "Hand")
                  < first_move(CAMOUFLAGE, "Hand", "SpellZone"))
            if route == "wave-pop":
                discard = first_move(SHIELD, "Hand", "Grave")
                check("Wave discarded Shield after revival and destroyed Warwolf before Ka's trigger",
                      0 <= revival < discard and any(discard < i < trigger and t == 2 for i, t in cleared))
            if route == "wave-preserve":
                check("Wave declined the optional discard and Ka battled Warwolf",
                      not any(t <= 2 and origin == "Hand" and target == "Grave" and i > revival
                              for i, t, _, origin, target in moves)
                      and "(0 's " + names[KA] + " attack  1 's " + names[WARWOLF] + ")" in lines)
        elif route == "recycle":
            if MALICE in scenario["draws"]:
                check("Malice did not interrupt a clean Wave revival", not activated(MALICE))
            check("Mastery discarded Camouflage before the Wave activation",
                  0 <= first_effect(MASTERY, "SpellZone") < first_move(CAMOUFLAGE, "Hand", "Grave")
                  < first_effect(WAVE, "Grave"))
            check("Camouflage returned banished Wave as cost and set itself before Ka arrived",
                  0 <= banish < first_effect(CAMOUFLAGE, "Grave") < first_move(WAVE, "Removed", "Deck")
                  < first_move(CAMOUFLAGE, "Grave", "SpellZone") < revival)
            check("Revived Ka searched the recycled Wave and set it",
                  0 <= revival < first_effect(KA, "MonsterZone") < first_move(WAVE, "Deck", "Hand")
                  < first_move(WAVE, "Hand", "SpellZone"))
        elif route == "dodge":
            prison = first_effect(PRISON, "SpellZone", "1", 3)
            dodge = first_effect(CAMOUFLAGE, "SpellZone", by_turn=3, after_index=prison)
            sent = first_move(KA, "MonsterZone", "Grave", 3)
            check("Camouflage chained to Dimensional Prison targeting Ka",
                  0 <= prison < dodge and "(MonsterZone 's " + names[KA] + " become target)" in lines[prison:dodge])
            check("Camouflage sent and revived Ka before Prison could banish it",
                  0 <= dodge < sent < first_move(KA, "Grave", "MonsterZone", 3, sent)
                  and not moved(KA, "MonsterZone", "Removed", 3))
        else:
            mirror = first_effect(MIRROR_FORCE, "SpellZone", "1", 3)
            replacement = first_move(CAMOUFLAGE, "SpellZone", "Grave", 3)
            check("Camouflage was live against Mirror Force", 0 <= first_move(CAMOUFLAGE, "Hand", "SpellZone")
                  < first_effect(CAMOUFLAGE, "SpellZone", by_turn=3) < mirror)
            check("Camouflage replaced destruction while Ka stayed on the field",
                  0 <= revival < mirror < replacement and not any(
                      i > revival and t <= 3 and name == names[KA] and origin == "MonsterZone"
                      for i, t, name, origin, _ in moves))
            reset = first_move(CAMOUFLAGE, "Grave", "SpellZone", 3)
            check("Camouflage recycled Wave and reset after protecting Ka",
                  0 <= replacement < first_effect(CAMOUFLAGE, "Grave", by_turn=3)
                  < first_move(WAVE, "Removed", "Deck", 3) < reset)
            sent = first_move(KA, "MonsterZone", "Grave", 4)
            check("Camouflage refreshed Ka to search the recycled Wave next turn",
                  0 <= reset < first_effect(CAMOUFLAGE, "SpellZone", by_turn=4, after_index=reset)
                  < sent < first_move(KA, "Grave", "MonsterZone", 4, sent)
                  < first_effect(KA, "MonsterZone", by_turn=4, after_index=sent)
                  < first_move(WAVE, "Deck", "Hand", 4))
    elif route in ("board", "sentence", "backrow", "late-sentence", "sanctuary-room", "mixed"):
        letter_names = {names[code] for code in MESSAGES}
        placed = [(index, t, name, destination) for index, t, name, origin, destination in moves
                  if name in letter_names and origin in ("Hand", "Deck", "Grave")
                  and destination in ("MonsterZone", "SpellZone")]
        winning = [(index, t) for index, t, board in snapshots
                   if board[(names[BOARD], "SpellZone")] > 0 and all(
                       board[(names[code], "MonsterZone")] + board[(names[code], "SpellZone")] > 0
                       for code in MESSAGES)]
        check("all four distinct messages observed with Destiny Board", bool(winning))
        check("authoritative duel win received", any("Duel finished against " in line and ", result: Win" in line for line in lines))
        check("messages were not consumed before the win", not any(name in letter_names
              and origin in ("MonsterZone", "SpellZone") and destination not in ("MonsterZone", "SpellZone")
              for _, _, name, origin, destination in moves))
        if route in ("board", "sentence"):
            check("Sanctuary placed message monsters", all(any(name == names[code] and destination == "MonsterZone"
                  for _, _, name, destination in placed) for code in MESSAGES))
        if route in ("backrow", "late-sentence", "sanctuary-room", "mixed"):
            zones = ["SpellZone"] * 4
            check("Board completed I/N/A/L on turns two, four, six and eight",
                  [(t, name) for _, t, name, _ in placed] == [(2 * n, names[c]) for n, c in enumerate(MESSAGES, 1)]
                  and turn == 8 and bool(winning) and winning[0][1] == 8)
            if route == "backrow":
                check("Judgment stayed in hand regardless of opening order",
                      moved(BOARD, "Hand", "SpellZone") and not moved(JUDGMENT, "Hand", "SpellZone", 8))
            elif route == "sanctuary-room":
                crowded = CAMOUFLAGE in scenario["draws"]
                zones[:3] = ["MonsterZone"] * 3
                if crowded:
                    zones[3] = "MonsterZone"
                check("Sanctuary had the expected support traps in play",
                      all(moved(code, "Hand", "SpellZone") for code in (JUDGMENT, SHIELD))
                      and moved(WAVE, "Hand", "SpellZone", 3)
                      and moved(CAMOUFLAGE, "Hand", "SpellZone", 5) == crowded)
                check("Octhros summoned only with a spare backrow slot for L",
                      moved(RHINO, "Hand", "MonsterZone")
                      and moved(OCTHROS, "Hand", "MonsterZone", 7) == (not crowded))
            else:
                if route == "mixed":
                    zones[2:] = ["MonsterZone"] * 2
                    check("Sanctuary arrived between N and A", 0 <= first_move(MESSAGES[1], "Hand", "SpellZone", 4)
                          < first_effect(SANCTUARY, "SpellZone", by_turn=5)
                          < first_move(MESSAGES[2], "Hand", "MonsterZone", 6))
                else:
                    check("Warwolf pressure left 2000 LP before the last letter",
                          "(0 got damage , LifePoint left = 2000)" in lines)
                placed_at = first_move(SENTENCE, "Hand", "SpellZone", 7)
                flip = first_effect(SENTENCE, "SpellZone", by_turn=8)
                check("Sentence set after A and paid its own cost before placing L",
                      0 <= first_move(MESSAGES[2], "Hand", zones[2], 6) < placed_at < flip
                      < first_effect(SENTENCE, "SpellZone", by_turn=8, after_index=flip)
                      < first_move(SENTENCE, "SpellZone", "Grave", 8) < first_move(MESSAGES[3], "Hand", zones[3], 8))
            check("Each letter used its available zone", [zone for _, _, _, zone in placed] == zones)
        elif route == "board":
            check("natural I/N/A/L sequence observed", [name for _, _, name, _ in placed] == [names[c] for c in MESSAGES])
            check("natural Board win reached by turn eight", bool(winning) and winning[0][1] <= 8)
            check("duel ended by turn eight", turn <= 8)
        else:
            check("Sentence activated before turn-five", activated(SENTENCE, by_turn=4))
            check("late letter L placed before A", next((i for i, _, n, _ in placed if n == names[MESSAGES[3]]), 10**9)
                  < next((i for i, _, n, _ in placed if n == names[MESSAGES[2]]), -1))
            check("accelerated Board win reached by turn four", bool(winning) and winning[0][1] <= 4)
            check("duel ended by turn four", turn <= 4)
    elif route == "interruption":
        interruption = scenario["interruption"]
        check("opponent used the configured interruption on turn one", activated(interruption, player="1"))
        check("Ruler reached the field despite interruption", moved(RULER, "Hand", "MonsterZone", by_turn=3)
              or moved(RULER, "Grave", "MonsterZone", by_turn=3))
        if interruption == DROLL:
            droll_at = next((i for i, t, owner, name, _ in activations
                             if t == 1 and owner == "1" and name == names[DROLL]), None)
            check("no deck-to-hand addition after Droll this turn", droll_at is not None
                  and not any(i > droll_at and t == 1 and origin == "Deck" and target == "Hand"
                              for i, t, _, origin, target in moves))
    elif route == "rank-three":
        check("Darius Xyz Summoned on turn one", moved(DARIUS, "Extra", "MonsterZone"))
        check("Machinex upgraded Darius on turn one", moved(MACHINEX, "Extra", "MonsterZone"))
        check("Cherubini was held with both Rhinos already drawn", not moved(CHERUBINI, "Extra", "MonsterZone"))
    elif route == "abomination":
        remaining = 1800 - 500 * scenario["opponent_cards"].count(FIRE)
        third_end = turn_event("(Go to End)", 3)
        fourth_end = turn_event("(Go to End)", 4)
        first = first_effect(ABOMINATION, "MonsterZone", by_turn=3)
        second = first_effect(ABOMINATION, "MonsterZone", by_turn=4, after_index=first)
        destroyed = first_move(RULER, "MonsterZone", "Grave", 4, second)
        check("The first End Phase trigger removed Dark Room after three direct attacks",
              0 <= first_move(RULER, "Grave", "MonsterZone") < first_move(ABOMINATION, "Extra", "MonsterZone", 3)
              < enemy_lp(remaining, 3) < third_end < first
              < turn_event("(1 's " + names[DARK_ROOM] + " from SpellZone move to Grave)", 3)
              and all(0 <= turn_event("(" + names[code] + " direct attack!!)", 3) < third_end
                      for code in (ABOMINATION, RULER, GUIDE)))
        check("Abomination triggered again in the opponent's End Phase with Board still progressing",
              0 <= turn_event("(1 's " + names[BOUNDER] + " from Hand move to MonsterZone)", 4)
              < fourth_end < second and fourth_end < first_move(MESSAGES[1], "Deck", "MonsterZone", 4))
        if remaining == 800:
            check("Abomination destroyed Ruler and the 850 burn finished turn four",
                  0 <= second < destroyed < first_effect(RULER, "Grave", by_turn=4)
                  < first_move(RULER, "Grave", "Hand", 4)
                  < turn_event("(1 's " + names[BOUNDER] + " from MonsterZone move to MonsterZone)", 4)
                  < enemy_lp(0, 4) and turn == 4)
        else:
            check("At 1300 LP Abomination removed Bounder, preserved Ruler and attacked next turn",
                  0 <= second < turn_event("(1 's " + names[BOUNDER] + " from MonsterZone move to Grave)", 4)
                  < turn_event("(" + names[ABOMINATION] + " direct attack!!)", 5)
                  < enemy_lp(0, 5) and destroyed < 0
                  and first_effect(RULER, "Grave", by_turn=4) < 0)
    elif route == "direct-dodge":
        boss, battle_turn = (KA, 3) if KA in scenario["hand"] else (RULER, 5 if scenario.get("early") else 7)
        counter = scenario.get("counter")
        trap = next((code for code in (PRISON, ARMOR, CYLINDER) if code in scenario["opponent_cards"]), None)
        attack = "(" + names[boss] + " direct attack!!)"
        first = turn_event(attack, battle_turn)
        second = turn_event(attack, battle_turn, first)
        camo = first_effect(CAMOUFLAGE, "SpellZone", by_turn=battle_turn, after_index=first)
        sent = first_move(boss, "MonsterZone", "Grave", battle_turn, first)
        returned = first_move(boss, "Grave", "MonsterZone", battle_turn, sent)
        check("Camouflage sent and revived the attacker between exactly two direct attack declarations",
              0 <= first < camo < sent < returned < second and turn_event(attack, battle_turn, second) < 0
              and not moved(boss, "MonsterZone", "Removed", battle_turn))
        if trap:
            response = first_effect(trap, "SpellZone", "1", battle_turn)
            target = "(MonsterZone 's " + names[boss] + " become target)"
            check("The opposing Trap targeted the attacker before Camouflage selected it",
                  0 <= first < response < turn_event(target, battle_turn, response)
                  < camo < turn_event(target, battle_turn, camo) < sent)
            spent = turn_event("(1 's " + names[trap] + " from SpellZone move to Grave)", battle_turn)
            if counter:
                answer = first_effect(counter, "SpellZone", by_turn=7, after_index=response)
                cost = (first_move(RULER, "Grave", "Removed", 7, answer) if counter == SHIELD
                        else turn_event("(0 got damage , LifePoint left = 4000)", 7, answer))
                other = JUDGMENT if counter == SHIELD else SHIELD
                check(names[counter] + " paid the cost and protected the first hit without spending other Traps",
                      0 <= enemy_lp(3600, 5) < first_move(MESSAGES[2], "Deck", "MonsterZone", 6)
                      < first < response < turn_event(target, 7, response) < answer < cost
                      < spent < enemy_lp(1400, 7) < camo
                      and first_effect(other, "SpellZone", by_turn=7, after_index=first) < 0
                      and not activated(WAVE, by_turn=7))
                check("Camouflage gave Ruler the second hit for the turn-seven win",
                      0 <= camo < second < enemy_lp(0, 7) and turn == 7)
            elif trap == CYLINDER:
                check("Cylinder inflicted no reflected damage and only the second attack connected",
                      0 <= enemy_lp(6000) < first < second < enemy_lp(2900, 3)
                      and not any("got damage" in line for line in lines[first:second]))
            else:
                check("The opposing Trap left play without damage before the second attack",
                      0 <= camo < spent < second and not any("got damage" in line for line in lines[first:second]))
            if boss == KA:
                check("Ka dealt 3100 on the second attempt and Board placed N next turn",
                      0 <= second < enemy_lp(2900 if trap == CYLINDER else 4900, 3)
                      < first_move(MESSAGES[1], "Hand", "MonsterZone", 4))
            elif scenario.get("early"):
                check("At 5800 LP Camouflage dodged on turn five, preserving Wave, Judgment and Shield's counter",
                      0 <= enemy_lp(5800, 3) < first < second < enemy_lp(3600, 5)
                      and not activated(WAVE, by_turn=5) and not activated(JUDGMENT, by_turn=5)
                      and first_effect(SHIELD, "SpellZone", by_turn=5, after_index=first) < 0)
                retry = turn_event(attack, 7)
                finish = turn_event(attack, 7, retry)
                check("Board placed A and the next Camouflage use won on turn seven",
                      0 <= first_move(MESSAGES[2], "Deck", "MonsterZone", 6)
                      < retry < enemy_lp(1400, 7) < first_effect(CAMOUFLAGE, "SpellZone", by_turn=7, after_index=retry)
                      < finish < enemy_lp(0, 7) and turn_event(attack, 7, finish) < 0 and turn == 7)
            elif not counter:
                check("Without Judgment, Ruler dealt 2200 on the retry and Board finished next turn",
                      0 <= first_move(MESSAGES[2], "Deck", "MonsterZone", 6) < first < second
                      < enemy_lp(1400, 7) < turn_event("(Go to End)", 8)
                      < first_effect(BOARD, "SpellZone", by_turn=8, after_index=second)
                      < max(first_move(MESSAGES[3], "Hand", zone, 8) for zone in ("MonsterZone", "SpellZone"))
                      and first_effect(JUDGMENT, "SpellZone", by_turn=7) < 0 and turn == 8)
        else:
            check("Without disruption, Ruler dealt damage twice before a fourth letter was needed",
                  0 <= first_move(MESSAGES[2], "Deck", "MonsterZone", 6) < first
                  < enemy_lp(1400, 7) < camo < second < enemy_lp(0, 7) and turn == 7
                  and not moved(OCTHROS, "Hand", "MonsterZone", 7))
    elif route == "ojama":
        full = SHIELD in scenario["draws"]
        end = turn_event("(Go to End)", 8)
        board = first_effect(BOARD, "SpellZone", by_turn=8, after_index=end)
        camo = first_effect(CAMOUFLAGE, "SpellZone", by_turn=8, after_index=end)
        sent = first_move(KA, "MonsterZone", "Grave", 8, end)
        monsters = turn_event("*********Bot Monster*********", 8)
        spells = turn_event("*********Bot Spell*********", 8)
        occupied = [BOARD, CAMOUFLAGE, SANCTUARY, *MESSAGES[1:3]] + ([SHIELD] if full else [])
        check("Ojama Trio filled the monster row beside Ka and I, then N and A occupied the back row",
              0 <= first_move(MESSAGES[0], "Deck", "MonsterZone", 2)
              < first_effect(OJAMA_TRIO, "SpellZone", "1", 3)
              < first_move(MESSAGES[1], "Hand", "SpellZone", 4)
              < first_move(MESSAGES[2], "Hand", "SpellZone", 6) < spells < monsters < end < board
              and Counter(filter(None, lines[spells + 1:monsters])) == Counter(names[c] for c in occupied)
              and Counter(filter(None, lines[monsters + 1:monsters + 8]))
              == Counter(names[c] for c in [KA, MESSAGES[0], OJAMA_TOKEN, OJAMA_TOKEN, OJAMA_TOKEN]))
        if full:
            letter = first_move(MESSAGES[3], "Deck", "MonsterZone", 8)
            check("Camouflage chained to Board and sent Ka without reviving it into the final slot",
                  0 <= board < camo < turn_event("(MonsterZone 's " + names[KA] + " become target)", 8, camo)
                  < sent < letter and first_move(KA, "Grave", "MonsterZone", 8, sent) < 0)
        else:
            letter = first_move(MESSAGES[3], "Hand", "SpellZone", 8)
            check("The spare back row allowed L to enter without spending Ka or Camouflage",
                  0 <= board < letter and camo < 0 and sent < 0)
        check("The last letter won on turn eight",
              0 <= letter < turn_event("Duel finished against OpponentQA, result: Win", 8) and turn == 8)
    elif route == "attack-refresh":
        initial = 8000 - scenario["opponent_cards"].count(FIRE) * 500
        attack = "(" + names[KA] + " direct attack!!)"
        first = turn_event(attack, 3)
        health = enemy_lp(initial - 3000, 3)
        second = turn_event(attack, 3, first)
        flip = first_effect(CAMOUFLAGE, "SpellZone", by_turn=2)
        refresh = first_effect(CAMOUFLAGE, "SpellZone", by_turn=3, after_index=flip)
        sent = first_move(KA, "MonsterZone", "Grave", 3)
        check("Ka searched Wave and Board placed I before battle",
              0 <= first_move(KA, "Hand", "MonsterZone") < first_move(WAVE, "Deck", "Hand")
              < first_effect(WAVE, "SpellZone", by_turn=2) < enemy_lp(initial)
              < first_move(MESSAGES[0], "Deck", "MonsterZone", 2))
        if SWORDS in scenario["opponent_cards"]:
            check("Swords blocked the attack and Camouflage kept Ka in play",
                  0 <= flip < first_effect(SWORDS, "SpellZone", "1", 2)
                  and first < 0 and sent < 0 and refresh < 0 and moved(MESSAGES[1], "Hand", "MonsterZone", 4))
        elif CAMOUFLAGE not in scenario["hand"]:
            check("Without Camouflage, Ka attacked only once and Board continued",
                  0 <= first < health < first_move(MESSAGES[1], "Hand", "MonsterZone", 4)
                  and flip < 0 and refresh < 0 and second < 0 and sent < 0)
        else:
            partner = scenario["draws"][0]
            if partner in (BANISHMENT, MALICE):
                check("Ka and the summoned Spirit stayed on the field for battle",
                      0 <= first_move(partner, "Hand", "MonsterZone", 3) < first
                      and not moved(partner, "MonsterZone", "Grave", 3)
                      and not moved(MUCKRAKER, "Extra", "MonsterZone", 3))
            check("Camouflage refreshed Ka only after the first attack dealt damage",
                  0 <= flip < first < health < refresh < sent < first_move(KA, "Grave", "MonsterZone", 3) < second)
            check("The revived Ka attacked again with Octhros in the GY",
                  0 <= second < enemy_lp(max(0, initial - 6100), 3) and turn_event(attack, 3, second) < 0)
            if initial == 6000:
                check("Ka finished the duel on turn three", turn == 3 and enemy_lp(0, 3) >= 0)
            else:
                check("Board continued after the nonlethal second attack",
                      0 <= enemy_lp(400, 3) < first_move(MESSAGES[1], "Hand", "MonsterZone", 4))
    elif route == "bounder":
        blocked = SWORDS in scenario["opponent_cards"]
        start_lp = 7500 if FIRE in scenario["opponent_cards"] else 8000
        after_burn = start_lp - 850
        revived = first_move(RULER, "Grave", "MonsterZone")
        control = turn_event("(1 's " + names[BOUNDER] + " from MonsterZone move to MonsterZone)")
        search = first_move(WAVE, "Deck", "Hand")
        returned = first_move(RULER, "Hand", "MonsterZone")
        check("Reborn preceded Ka and Ruler took Reflect Bounder",
              0 <= first_effect(REBORN, "SpellZone") < revived < first_effect(KA, "Hand")
              < first_move(RULER, "MonsterZone", "Grave") < first_move(KA, "Hand", "MonsterZone")
              < first_move(RULER, "Grave", "Hand") < control)
        check("Ruler inflicted half of Bounder's ATK and returned after Ka fetched Wave",
              (start_lp == 8000 or 0 <= enemy_lp(start_lp, 1) < control)
              and 0 <= control < enemy_lp(after_burn) < search < returned)
        if scenario["draws"].count(RULER_PRINT) == 2:
            check("Both Rulers went to the GY before Reborn",
                  sum(1 for i, t, n, src, dst in moves if i < revived and n == names[RULER]
                      and src == "Hand" and dst == "Grave") == 2)
        if blocked:
            phoenix = first_move(PHOENIX, "Extra", "MonsterZone")
            stolen = first_move(BOUNDER, "MonsterZone", "Grave")
            removed = turn_event("(1 's " + names[SWORDS] + " from SpellZone move to Grave)")
            check("Phoenix used Bounder and Ka then discarded Wave to remove Swords",
                  0 <= first_effect(SWORDS, "SpellZone", "1") < returned < stolen < phoenix
                  and returned < first_move(KA, "MonsterZone", "Grave") < phoenix
                  < first_effect(PHOENIX, "MonsterZone") < first_move(WAVE, "Hand", "Grave") < removed)
            check("Wave revived Ka and Ka dealt 3400 before the finish",
                  0 <= removed < first_effect(WAVE, "Grave") < first_move(WAVE, "Grave", "Removed")
                  < first_move(KA, "Grave", "MonsterZone") < enemy_lp(after_burn - 3400)
                  < enemy_lp(after_burn - 5600) < enemy_lp(0))
        else:
            check("An open battle kept Wave set and skipped Phoenix",
                  not activated(SWORDS, "1", 2) and not moved(PHOENIX, "Extra", "MonsterZone", 2)
                  and 0 <= returned < first_move(WAVE, "Hand", "SpellZone")
                  < enemy_lp(3650) < enemy_lp(1450) < enemy_lp(0))
        check("The duel finished on turn two", turn == 2 and enemy_lp(0) >= 0)
    elif route == "muckraker-wave":
        # The set monster's identity is observed only when it enters the GY.
        initial = 8000 - scenario["opponent_cards"].count(FIRE) * 500
        partner = CURSE if initial == 7000 else RULER
        cleared_at = turn_event("(1 's " + names[MARSHMALLON] + " from MonsterZone move to Grave)")
        search = first_move(WAVE, "Deck", "Hand")
        muck = first_effect(MUCKRAKER, "MonsterZone")
        check("Ka removed the set monster before Reborn",
              0 <= enemy_lp(initial, 1) < first_effect(KA, "Hand") < cleared_at
              < first_move(KA, "Hand", "MonsterZone") < search < first_effect(REBORN, "SpellZone"))
        check("Muckraker discarded Wave to revive " + names[partner] + " after using both Level 8s",
              0 <= first_move(RULER, "Grave", "MonsterZone") < first_move(RULER, "MonsterZone", "Grave") < muck
              and 0 <= first_move(KA, "MonsterZone", "Grave") < muck < first_move(WAVE, "Hand", "Grave")
              < first_move(partner, "Grave", "MonsterZone", after_index=muck) < first_effect(WAVE, "Grave"))
        check("Wave preferred Ka over the other Ruler for lethal at " + str(initial) + " LP",
              0 <= first_move(WAVE, "Grave", "Removed") < first_move(KA, "Grave", "MonsterZone")
              < enemy_lp(initial - 3400) < enemy_lp(800 if partner == CURSE else 900) < enemy_lp(0) and turn == 2)
    elif route == "rage":
        summon = first_move(RAGE, "Extra", "MonsterZone", 5)
        trigger = first_effect(RAGE, "MonsterZone", by_turn=6)
        check("Tour Guide recovered from Crow and Muckraker revived Ruler",
              0 <= first_effect(WAVE, "Grave") < first_effect(CROW, "Hand", "1")
              < first_move(KA, "Grave", "Removed") < first_move(GUIDE, "Hand", "MonsterZone", 3)
              < first_effect(MUCKRAKER, "MonsterZone", by_turn=3) < first_move(RULER, "Grave", "MonsterZone", 3))
        check("Rage joined Ruler and the opponent reached 500 LP",
              0 <= first_move(RHINO, "Grave", "MonsterZone", 5) < summon < enemy_lp(500, 5))
        if CYBER_DRAGON in scenario["opponent_cards"]:
            cyber = turn_event("(1 's " + names[CYBER_DRAGON] + " from Hand move to MonsterZone)", 6)
            destroyed = first_move(RULER, "MonsterZone", "Grave", 6, summon)
            returned = first_move(RULER, "Grave", "Hand", 6)
            check("Rage destroyed Ruler in response to Cyber Dragon",
                  0 <= cyber < trigger < destroyed < first_effect(RULER, "Grave", by_turn=6) < returned)
            check("Both Dark Spirits triggered before lethal control resolved",
                  all(0 <= destroyed < first_effect(spirit, "Grave", by_turn=6, after_index=destroyed) < returned
                      for spirit in (BANISHMENT, MALICE)))
            check("Ruler took Cyber Dragon and burned for game",
                  0 <= returned < turn_event("(1 's " + names[CYBER_DRAGON] + " from MonsterZone move to MonsterZone)", 6)
                  < enemy_lp(0, 6) and turn == 6)
        else:
            check("No Rage activation without a target and Board placed A before lethal",
                  trigger < 0 and 0 <= summon < first_move(MESSAGES[2], "Hand", "MonsterZone", 6) < enemy_lp(0, 7))
    elif route == "curse":
        revived = first_move(CURSE, "Grave", "MonsterZone", 2)
        destroyed = first_move(CURSE, "MonsterZone", "Grave", 6)
        check("Banishment revived Curse into the first Warwolf",
              0 <= first_effect(BANISHMENT, "Hand", by_turn=2) < revived < enemy_lp(7200)
              < first_effect(SWORDS, "SpellZone", "1", 2))
        if GOLEM in scenario["opponent_cards"]:
            reset = first_move(CURSE, "Grave", "MonsterZone", 6, destroyed)
            check("Curse returned in the End Phase after Golem destroyed it",
                  0 <= turn_event("(1 's " + names[GOLEM] + " attack  0 's " + names[CURSE] + ")", 6)
                  < destroyed < first_effect(CURSE, "Grave", by_turn=6) < reset)
            check("Curse destroyed both monsters and Swords together",
                  all(0 <= reset < turn_event("(1 's " + names[code] + " from " + zone + " move to Grave)", 6, reset)
                      for code, zone in ((WARWOLF, "MonsterZone"), (GOLEM, "MonsterZone"), (SWORDS, "SpellZone"))))
        else:
            check("Curse stayed on the field against Warwolf",
                  destroyed < 0 and not activated(CURSE, by_turn=6))
        check("All four backrow messages completed the Board win",
              all(moved(code, "Hand", "SpellZone", 8) for code in MESSAGES) and turn == 8
              and any("Duel finished against " in line and ", result: Win" in line for line in lines))
    elif route == "spirit-refresh":
        spirit = scenario["hand"][2]
        recovered = first_move(spirit, "Grave", "Hand")
        response = first_effect(spirit, "Hand", by_turn=2)
        revived = first_move(KA, "Grave", "MonsterZone", 2)
        camo = first_effect(CAMOUFLAGE, "SpellZone", by_turn=2)
        sent = first_move(KA, "MonsterZone", "Grave", 2)
        refreshed = first_move(KA, "Grave", "MonsterZone", 2, sent)
        check("Spirit returned for turn two with Camouflage set",
              0 <= first_move(spirit, "Hand", "Grave") < first_move(KA, "Hand", "Grave")
              < recovered < first_move(CAMOUFLAGE, "Hand", "SpellZone") < response)
        check("Spirit revived Ka before Camouflage activated",
              0 <= response < first_move(spirit, "Hand", "Grave", 2, recovered) < revived < camo)
        if spirit == MALICE:
            check("Malice responded to Double Summon",
                  0 <= first_effect(DOUBLE_SUMMON, "SpellZone", "1", 2) < response)
        else:
            attack = turn_event("(1 's " + names[WARWOLF] + " attack  0 's " + names[KA] + ")")
            check("Banishment redirected Warwolf into Ka before the refresh",
                  0 <= revived < attack < turn_event("(1 got damage , LifePoint left = 7000)") < camo
                  and any(attack < i < camo for i, t in cleared if t == 2))
        check("Ka searched only after Camouflage sent and revived it",
              0 <= camo < sent < refreshed < first_effect(KA, "MonsterZone", by_turn=2)
              < first_move(WAVE, "Deck", "Hand", 2))
        check("Spirit returned to hand again after the refresh",
              0 <= refreshed < first_effect(spirit, "Grave", by_turn=2, after_index=sent)
              < first_move(spirit, "Grave", "Hand", 2, sent))
    elif route in ("ruler-finish", "ruler-battle"):
        revived = first_move(RULER, "Grave", "MonsterZone", 2)
        destroyed = first_move(RULER, "MonsterZone", "Grave", 2)
        returned = first_move(RULER, "Grave", "Hand", 2)
        if route == "ruler-finish":
            enemy, remaining = WARWOLF, 7000
            check("Rhino sent Ruler and Mastery found Ka before Monster Reborn",
                  0 <= first_effect(RHINO, "Grave") < first_move(RULER, "Deck", "Grave")
                  < first_effect(MASTERY, "SpellZone") < first_move(KA, "Deck", "Hand")
                  < first_effect(REBORN, "SpellZone") < revived)
            check("Ka destroyed the revived Ruler and searched Wave",
                  0 <= revived < first_effect(KA, "Hand") < destroyed < first_move(KA, "Hand", "MonsterZone")
                  < first_effect(KA, "MonsterZone") < first_move(WAVE, "Deck", "Hand"))
        else:
            enemy, remaining = FROSTOSAURUS, 6700
            attack = turn_event("(1 's " + names[enemy] + " attack  0 's " + names[RULER] + ")")
            check("Banishment redirected Frostosaurus into Ruler",
                  0 <= first_effect(BANISHMENT, "Hand", by_turn=2) < revived < attack
                  < turn_event("(0 got damage , LifePoint left = 7600)") < destroyed)
        control = turn_event("(1 's " + names[enemy] + " from MonsterZone move to MonsterZone)")
        burn = turn_event("(1 got damage , LifePoint left = " + str(remaining) + ")")
        check("Ruler returned to hand, took control and inflicted half the monster's ATK",
              0 <= destroyed < first_effect(RULER, "Grave", by_turn=2) < returned < control < burn)
        if route == "ruler-finish":
            check("Ruler summoned itself and the three direct attacks finished turn two",
                  0 <= burn < first_effect(RULER, "Hand") < first_move(RULER, "Hand", "MonsterZone")
                  < turn_event("(1 got damage , LifePoint left = 4000)")
                  < turn_event("(1 got damage , LifePoint left = 1800)")
                  < turn_event("(1 got damage , LifePoint left = 0)") and turn == 2)
        else:
            check("Board still placed I after the burn", 0 <= burn < first_move(MESSAGES[0], "Hand", "SpellZone", 2))
    elif route == "ruler-destroy":
        check("opponent activated Mirror Force", activated(MIRROR_FORCE, player="1", by_turn=3))
        check("Ruler was destroyed from the field", moved(RULER, "MonsterZone", "Grave", by_turn=3))
        check("Ruler returned itself to hand", moved(RULER, "Grave", "Hand", by_turn=3))
        return_at = next((i for i, t, n, origin, target in moves if t <= 3 and n == names[RULER]
                          and origin == "Grave" and target == "Hand"), None)
        check("Ruler took the opponent's monster at resolution", return_at is not None and any(
            i > return_at and line == "(1 's " + names[WARWOLF] + " from MonsterZone move to MonsterZone)"
            for i, line in enumerate(lines)))
        check("Ruler inflicted the half-ATK burn", return_at is not None and any(
            i > return_at and line == "(1 got damage , LifePoint left = 7000)"
            for i, line in enumerate(lines)))
    check("no retry, invalid selection or runtime error", not any(re.search(
        r"MSG_RETRY|Duel retry|Invalid card selection|Fail to select|Tick Error|Run Error|Unhandled Exception", line, re.I)
        for line in lines))
    return {"passed": all(check["passed"] for check in checks), "checks": checks,
            "observedTurns": turn, "firstThreeTurnOwnMoves": [move for move in moves if move[1] <= 3]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("bot-exe", "opponent-exe", "data-root", "server", "deck", "output-dir"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--scenarios", help="Comma-separated names; omitted runs all scenarios for the supplied deck")
    parser.add_argument("--timeout", type=float, default=90)
    parser.add_argument("--mono", type=Path, help="Mono executable for non-Windows .exe clients; otherwise searches PATH")
    args = parser.parse_args()
    if not 10 <= args.timeout <= 300:
        parser.error("timeout must be 10..300 seconds")
    for name in ("bot_exe", "opponent_exe", "data_root", "server", "deck"):
        setattr(args, name, getattr(args, name).resolve(strict=True))
    mono = None
    if os.name != "nt" and any(path.suffix.lower() == ".exe" for path in (args.bot_exe, args.opponent_exe)):
        mono_input = args.mono or shutil.which("mono")
        if not mono_input:
            parser.error("Mono is required for .exe clients on this platform; install it or pass --mono")
        mono = Path(mono_input).resolve(strict=True)
    deck = fixture_deck.read_deck(args.deck)
    try:
        scenarios = scenarios_for_deck(deck["main"])
    except ValueError as error:
        parser.error(str(error))
    available = {scenario["name"] for scenario in scenarios}
    selected = set(args.scenarios.split(",")) if args.scenarios else available
    if selected - available:
        parser.error("Unknown scenario for this deck: " + ", ".join(sorted(selected - available)))
    root = Path(__file__).resolve().parents[4]
    spec = importlib.util.spec_from_file_location("destiny_board_native_smoke", root / "SKYNET/Tools/Skynet/native_smoke.py")
    smoke = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(smoke)
    original_launch = smoke.launch

    def launch_fixture(command, cwd, log):
        # Hand 3 wins the target's first-turn cases. In second-turn cases
        # Hand 1 loses to the opponent's Hand 2, which explicitly chooses first.
        if not second and "Name=SkynetQA" in command:
            command = ["Hand=3" if arg == "Hand=1" else arg for arg in command]
        if second and "Name=OpponentQA" in command:
            command = [*command, "GoFirst=true"]
        if mono is not None and Path(command[0]) in (args.bot_exe, args.opponent_exe) and Path(command[0]).suffix.lower() == ".exe":
            command = [str(mono), *command]
        return original_launch(command, cwd, log)

    smoke.launch = launch_fixture
    out = args.output_dir.resolve()
    out.mkdir(parents=True, exist_ok=False)
    database = args.data_root / "locales/en-US/cards.cdb"
    scripts = args.data_root / "script.zip"
    with closing(sqlite3.connect(database.as_uri() + "?mode=ro", uri=True)) as connection:
        names = dict(connection.execute("SELECT id,name FROM texts"))
    result = {"format": "destiny-board-native-checks-v2", "purpose": "Script-backed route milestones and completion, not strength",
              "harnessSha256": digest(Path(__file__).resolve()),
              "fixtureDeckSha256": digest(Path(fixture_deck.__file__)),
              "nativeSmokeSha256": digest(root / "SKYNET/Tools/Skynet/native_smoke.py"),
              "botSha256": digest(args.bot_exe), "opponentSha256": digest(args.opponent_exe),
              "serverSha256": digest(args.server), "databaseSha256": digest(database),
              "scriptsSha256": digest(scripts), "deckSha256": digest(args.deck),
              "coreSeed": None, "noShuffle": True, "noDeckCheck": True,
              "opponentRps": 2, "training": False, "scenarios": []}
    result["platform"] = os.name
    result["mono"] = str(mono) if mono is not None else None
    result["standardDeck"] = scenarios is STANDARD_SCENARIOS
    for scenario in scenarios:
        if scenario["name"] not in selected:
            continue
        case = out / scenario["name"]
        second = scenario.get("second", False)
        inputs = case / "inputs"
        inputs.mkdir(parents=True)
        shutil.copyfile(database, inputs / "cards.cdb")
        shutil.copyfile(scripts, inputs / "script.zip")
        opening = scenario["hand"] + scenario.get("draws", [])
        remaining = list(deck["main"])
        for code in opening:
            remaining.remove(code)
        target = inputs / "target.ydk"
        fixture_deck.write_deck(target, opening + remaining, deck["extra"])
        interruption = scenario.get("interruption")
        if scenario.get("passive"):
            opponent_cards = [SWORDS] * 40
        else:
            fixed = scenario.get("opponent_cards") or [code for code in (interruption, scenario.get("opponent_card"))
                                                       if code] or [SWORDS]
            opponent_cards = fixed + [WARWOLF] * (40 - len(fixed))
        opponent = inputs / "opponent.ydk"
        fixture_deck.write_deck(opponent, opponent_cards, [])
        settings = SimpleNamespace(server=args.server, bot_exe=args.bot_exe, opponent_exe=args.opponent_exe,
            timeout=args.timeout, policy="DestinyBoard",
            opponent_policy=scenario.get("opponent_policy", "Voiceless" if interruption else "OldSchool"),
            policy_seed=20261102, train=False, policy_group="destiny-board-fixture:" + scenario["name"],
            model=None, agent=None, opponent_agent=None, shadow=False, explain=False)
        duel = smoke.run_duel(settings, case, 1, target, opponent)
        log = case / "duel-01/client-0.log"
        trace = inspect_log(log, names, scenario) if log.is_file() else {"passed": False, "checks": [{"name": "client log exists", "passed": False}]}
        row = {**scenario, "targetRps": 1 if second else 3,
               "targetDeckSha256": digest(target), "opponentDeckSha256": digest(opponent),
               "duel": duel, "trace": trace, "passed": duel["status"] == "passed" and trace["passed"]}
        result["scenarios"].append(row)
        result["passed"] = all(row["passed"] for row in result["scenarios"])
        (out / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        failures = [check["name"] for check in trace["checks"] if not check["passed"]]
        print(scenario["name"] + ": " + ("PASS" if row["passed"] else "FAIL") + " " + "; ".join(failures), flush=True)
    return 0 if result.get("passed") else 1


if __name__ == "__main__":
    raise SystemExit(main())
