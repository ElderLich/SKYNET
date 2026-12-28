"""Frozen native SkyStriker2026 exam. No side deck, fixed openings or training."""
import argparse
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
import hashlib
import html
import json
import os
from pathlib import Path
import random
import re
import shutil
from types import SimpleNamespace

from sky2026_train import BOT, NAME, LEVEL, TRAIN, TEST, TRAINING_DECK, deck, host, check

GATES = ["MokeyMokey", "MokeyMokeyKing", "Dragunity"]
LV3 = [name for name, level in LEVEL.items() if level == 3]
ROSTER = {**TRAIN, **TEST}
RNG = random.SystemRandom()


def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


# Frozen, conservative audit of resolved friendly cards, before looking at
# the winner. Missing events and unsupported combinations stay unclassified.
BODIES = {14558127, 59438930, 23434538, 94145021, 37351134}
DRAW_COSTS = {70368879: 1, 20508881: 2, 71599346: 2}
SUPPORT = {5318639, 30271097, 34433770, 38817296, 98338153, 10045474}


def survival_evidence(prefix, hand, first_attack):
    # Stop before Main 2. Late engine access cannot repair the missed window.
    pool = Counter(map(int, hand))
    draws = Counter()
    pending = 0
    direct_link = False
    for event in re.finditer(
            r"\(0 draw (\d+) card\)|own draw resolved source=(\d+) hand=([\d,]+)"
            r"|own access card=(\d+) zone=(\w+) previous=(\d+)", prefix):
        count, source, held, card, zone, prior = event.groups()
        if count:
            if pending:
                return None
            pending = int(count)
        elif held:
            ids = list(map(int, held.split(",")))
            if not pending or pending > len(ids):
                return None
            pool.update(ids[-pending:])
            draws[int(source)] += pending
            pending = 0
        elif prior != "0":
            return None
        elif zone == "MonsterZone" and int(card) not in BODIES:
            if int(card) != 8491309 or direct_link:
                return None
            direct_link = True
        elif zone == "Hand" and int(card) not in SUPPORT:
            return None
    if pending or not draws[0] or not set(pool) <= BODIES | SUPPORT | set(DRAW_COSTS):
        return None
    # No unused dig is excused. A turn-one Roze can supply an End Phase
    # search. Two bodies across two normal summons can access Camellia.
    for code, size in DRAW_COSTS.items():
        # Power has a turn limit. Vision registers a per-mode turn flag.
        # Only going second gives exactly one own turn before the gate.
        copies = pool[code]
        if first_attack == 2 and code != 70368879:
            copies = min(copies, 1)
        if draws[code] < copies * size:
            return None
    if first_attack == 3 and (pool[37351134] or sum(pool[i] for i in BODIES) >= 2):
        return None
    # No line is assumed dead when conversion of enemy bodies is possible.
    extra = prefix.count("from Extra move to MonsterZone")
    if "from Grave move to MonsterZone" in prefix or extra != int(direct_link):
        return None
    if direct_link and (first_attack != 2 or not pool[37351134]):
        return None
    if (pool[98338153] or direct_link) and ("opening material risk=False" not in prefix or
                                            "opening material risk=True" in prefix):
        return None
    if pool[98338153] and re.search(r"\(1 's .*? activate effect from MonsterZone", prefix):
        return None
    return dict(rule="no-access-v2", seen=dict(pool), drawnBy=dict(draws),
                reason="No engine access after resolved draws or two-turn material pair")


def ratio(n, d):
    return n / d if d else None


def metrics(games):
    valid = [g for g in games if g["status"] == "passed"]
    wins = sum(g["won"] for g in valid)
    otk = sum(g["otk"] for g in valid)
    survival = [g for g in valid if g["route"] == "Survive"]
    recovered = sum(g["surviveWin"] for g in survival)
    return dict(valid=len(valid), invalid=len(games) - len(valid), wins=wins,
                winRate=ratio(wins, len(valid)), otkWins=otk, otkRate=ratio(otk, len(valid)),
                surviveGames=len(survival), surviveWins=recovered,
                surviveWinRate=ratio(recovered, len(survival)),
                otherWins=wins - otk - recovered)


def rate_text(n, d):
    return f"{n}/{d} ({100*n/d:.1f}%)" if d else "—"


def behavior_review(text):
    """Review observed choices, including wins. Flags never change the exam verdict."""
    turn = 0
    plan = pending = power = search = None
    projection = None
    answered = False
    raye = roze = False
    flags = []
    declared = set()
    returned = None

    def flag(line, kind):
        flags.append({"turn": turn, "line": line, "kind": kind})

    for line, event in enumerate(text.splitlines(), 1):
        # A later win can hide an abandoned finish. Only a closed battle
        # window makes this reviewable. An opponent action is context, not
        # evidence that it negated the projected line.
        if "turn start=" in event or "(Go to Main2)" in event or "(Go to End)" in event:
            if projection:
                flag(projection, "finish interrupted or changed after response" if answered
                     else "projected finish left open without observed response")
            projection = None
            answered = False
        if "turn start=" in event:
            turn = int(event.split("turn start=")[1].split()[0])
            declared.clear()
            returned = None
            plan = pending = power = search = None
            raye = roze = False
        if "observed-line lethal damage=" in event or "conditional pressure damage=" in event:
            if projection is None:
                projection = line
        if projection and "chainAdd " in event and "player=1 " in event:
            answered = True
        if "(1 got damage , LifePoint left = 0)" in event:
            projection = None
            answered = False
        if "main routes=" in event:
            raye = "Summon/26077387/RayeSummon" in event
            roze = "Summon/37351133/RozeSummon" in event
            plan = None
        if " route=" in event and ":RDA]" in event:
            route = event.split(" route=")[1].split(" > ")[0]
            plan = {"Linkage fuel -> Zero": 76072561, "Linkage fuel -> Kagari": 63288573}.get(route)
        if "Linkage commit summon=" in event:
            plan = int(event.split("Linkage commit summon=")[1].split()[0])
        if "committed=True" in event:
            if "/RozeSummon " in event and raye and roze:
                flag(line, "normal Roze with Raye offered")
            if "/LinkageEffect " in event and plan:
                pending = plan
            if "/PowerEffect " in event or "/71599345/PlannedRefill " in event:
                power = None
        if "Linkage replan unavailable=" in event:
            pending = None
        if pending and "own access card=" in event and "zone=MonsterZone previous=0" in event:
            actual = int(event.split("own access card=")[1].split()[0])
            if {76072561: 76072561, 63288574: 63288573}.get(actual, actual) != pending:
                flag(line, "Linkage summon differs from plan")
            pending = None
        if "chainResult " in event and "index=1" in event:
            pending = None
        if "Engage commit search=" in event:
            search = event.split("Engage commit search=")[1].split()[0]
        if search and "Engage resolve search=" in event:
            if event.split("Engage resolve search=")[1].split()[0] != search:
                flag(line, "Engage offered target changed")
            search = None
        if ":offers]" in event:
            power = line if "phase=End " in event and "71599345@SpellZone" in event else None
        if power and "movement=LoseField" in event:
            flag(power, "Power passed before field loss")
            power = None
        if "review alternative projected=ResolveZeroSearch handler=FinishMainForEnd" in event:
            flag(line, "ended main while waiting for Zero search")
        elif "review alternative projected=" in event:
            flag(line, "check tactical override")
        # GameBehavior resets Attacked at phase changes. Check public attack
        # declarations during the transfer before raising a review flag.
        move = re.search(r"\(([01]) 's (.+) from MonsterZone move to MonsterZone\)$", event)
        if move:
            if move[1] == "1":
                declared.discard(move[2])
            else:
                returned = move[2]
        attack = re.search(r"\(0 's (.+?) attack  1 's .+\)$|\((.+) direct attack!!\)$", event)
        if attack:
            declared.add(attack[1] or attack[2])
        if "review returned control card=" in event:
            if ("attacked=False" in event and "attackOffered=True" in event
                    and returned and returned != "UnKnowCard" and returned not in declared):
                flag(line, "returned control without observed attack")
            returned = None
    return flags


def grade(text, outcome, deck_name):
    turns = list(re.finditer(r"turn start=(\d+) player=([01])", text))
    check(turns and [int(t[1]) for t in turns] == list(range(1, len(turns) + 1)), "Missing turn")
    opening = re.search(r"turn state=1 enemyLP=8000 hand=([\d,]+)", text)
    check(opening and len(opening[1].split(",")) == 5, "Missing own opening")
    hand = opening[1].split(",")
    check(not (Counter(hand) - Counter(deck(NAME)[0])), "Unexpected opening card")
    check("embedded rules=" in text and "SKY26_BEGIN" not in text, "Expected ordinary Alter bot")
    first_attack = 3 if turns[0][2] == "0" else 2
    last = text[turns[-1].start():]
    lp = re.search(r"turn state=\d+ enemyLP=(\d+)", last)
    check(lp is not None, "Missing LP snapshot")
    won = outcome == "win"
    lethal = won and turns[-1][2] == "0" and "(1 got damage , LifePoint left = 0)" in last
    timing = len(turns) == first_attack if deck_name in GATES[:2] else int(lp[1]) >= 8000
    first_end = turns[first_attack].start() if len(turns) > first_attack else len(text)
    start = turns[0].start()
    window = text[start:first_end]
    if len(turns) >= first_attack:
        last_main = turns[first_attack-1].start()
        window = text[start:last_main] + re.split(
            r"\(Go to (?:Main2|End)\)", text[last_main:first_end], maxsplit=1)[0]
    evidence = survival_evidence(window, hand, first_attack)
    first_kill = lethal and len(turns) == first_attack
    if first_kill:
        evidence = None
    survive = evidence is not None
    recovered = survive and won and len(turns) > first_attack
    otk = lethal and timing and not survive
    passed = (otk or recovered) if deck_name in GATES else won
    route = "Survive" if survive else "OTK" if otk else "Other"
    return dict(hand=hand, firstAttackTurn=first_attack, turns=len(turns),
                lastPlayer=int(turns[-1][2]), lastStartLP=int(lp[1]), otk=otk,
                route=route, surviveWin=recovered, surviveEvidence=evidence,
                won=won, passed=passed, review=behavior_review(text))


def duel(cfg, target, index):
    path = cfg.out / target / f"{index:02}"
    path.mkdir(parents=True)
    (path / "inputs").mkdir()
    for name in ("cards.cdb", "script.zip"):
        os.link(cfg.out / "inputs" / name, path / "inputs" / name)
    paths = []
    for label, name in (("sky", NAME), ("other", ROSTER[target])):
        main, extra = deck(name)
        RNG.shuffle(main)
        p = path / (label + ".ydk")
        p.write_text("\n".join(["#main", *main, "#extra", *extra, "!side", ""]), encoding="ascii")
        paths.append(p)
    args = SimpleNamespace(server=cfg.server, timeout=150, private_cached_inputs=True,
                           bot_exe=BOT, opponent_exe=BOT, policy=NAME, opponent_policy=target,
                           policy_seed=RNG.randrange(1, 2_000_000_000), train=False,
                           policy_group="alter-exam", agent=None, opponent_agent=None,
                           shadow=False, model=None, explain=False, shuffle=True)
    # The harness alternates seating. Hand= is the RPS throw, not a deck order.
    number = 1 + (index - 1) % 2
    rec = host.run_duel(args, path, number, *paths)
    log = path / f"duel-{number:02}/client-{number-1}.log"
    row = dict(game=index, opponent=target, log=log.relative_to(cfg.out).as_posix(),
               match=rec["matchId"], result=rec.get("result"), status=rec["status"])
    try:
        check(rec["status"] == "passed" and not rec["noShuffle"] and not rec["forcedCleanup"],
              rec.get("error", "Invalid room"))
        text = log.read_text(encoding="utf8", errors="replace")
        check("live Lua archives=" in text and "MSG_RETRY" not in text, "Missing scripts or retry")
        row.update(grade(text, rec["result"], target))
    except ValueError as error:
        row.update(passed=False, status="invalid", error=str(error))
    (path / "check.json").write_text(json.dumps(row, indent=2), encoding="utf8")
    print(target, index, row["status"], row.get("result"), "T", row.get("turns"),
          "PASS" if row.get("passed") else "FAIL", row.get("error", ""), flush=True)
    return row


def report(cfg, summary):
    (cfg.out / "exam.json").write_text(json.dumps(summary, indent=2), encoding="utf8")
    rows, totals = [], []
    for stage in summary["stages"]:
        m = stage["metrics"]
        values = [stage["target"], rate_text(m["otkWins"], m["valid"]),
                  rate_text(m["surviveWins"], m["surviveGames"]),
                  str(m["otherWins"]), rate_text(m["wins"], m["valid"]),
                  str(m["invalid"]), stage["verdict"]]
        totals.append("<tr>" + "".join("<td>" + html.escape(v) + "</td>" for v in values) + "</tr>")
        for g in stage["games"]:
            rows.append("<tr><td>{}</td><td><a href='{}'>#{}</a></td><td>{}</td><td>{}</td>"
                        "<td>{}</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td></tr>".format(
                            html.escape(stage["target"]), html.escape(g["log"]), g["game"],
                            g.get("firstAttackTurn", "?"), g.get("turns", "?"), g.get("lastStartLP", "?"),
                            g.get("result"), g.get("route", "Invalid") + (" PASS" if g.get("passed") else " FAIL"),
                            ", ".join(g.get("hand", [])), "<br>".join(
                            "T{turn} L{line} {kind}".format(**note) for note in g.get("review", []))))
    doc = """<!doctype html><meta charset="utf-8"><title>Sky Striker Alter</title>
<style>body{font:16px system-ui;background:#0d1b30;color:#e2ebfa;padding:3vw}td,th{padding:9px;
text-align:left;border-bottom:1px solid #3a4864}a,b{color:#7ee9da}</style>
<h1>Sky Striker Alter · shuffled native exam</h1>"""
    doc += "<p>" + " · ".join(f"{s['target']} <b>{s['hits']}/{cfg.games}</b> {s['verdict']}"
                              for s in summary["stages"]) + "</p>"
    doc += "<p>OTK counts first eligible turn lethal for the two opening gates and one-turn lethal from 8000+ LP elsewhere. Survive requires verified missing access and a later win. Other wins never count as either. An invalid game blocks the stage.</p>"
    doc += "<table><tr><th>Opponent</th><th>OTK / valid</th><th>Survive wins / attempts</th><th>Other wins</th><th>All wins / valid</th><th>Invalid</th><th>Verdict</th></tr>" + "".join(totals) + "</table>"
    doc += "<table><tr><th>Deck</th><th>Log</th><th>First attack turn</th><th>End turn</th><th>LP at start of last turn</th><th>Result</th><th>Gate</th><th>Opening five</th><th>Review flags (turn and log line, ungraded)</th></tr>"
    (cfg.out / "index.html").write_text(doc + "".join(rows) + "</table>", encoding="utf8")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--out", required=True, type=Path)
    p.add_argument("--game", required=True, type=Path)
    p.add_argument("--data", required=True, type=Path)
    p.add_argument("--games", type=int, default=20)
    p.add_argument("--workers", type=int, default=3)
    cfg = p.parse_args()
    check(cfg.games >= 4 and cfg.games % 4 == 0 and 1 <= cfg.workers <= 4, "Bad sample or worker count")
    cfg.out = cfg.out.resolve()
    cfg.server = cfg.game.resolve() / "MDPro4_Data/Plugins/x86_64/ygoserver.dll"
    check(cfg.server.is_file() and BOT.is_file(), "Missing server or Debug binary")
    source = cfg.game / "Deck" / TRAINING_DECK.name
    sections = source.read_text(encoding="utf-8-sig").split("#main")[1].split("!side")[0].split("#extra")
    check([s.split() for s in sections] == list(deck(NAME)), "Main or Extra differs from owner's list")
    check(not cfg.out.exists(), "Use a new exam path")
    inputs = cfg.out / "inputs"
    inputs.mkdir(parents=True)
    for name in ("cards.cdb", "script.zip"):
        shutil.copyfile(cfg.data / name, inputs / name)
    os.environ["SKYSTRIKER_SCRIPT_ZIP"] = str(inputs / "script.zip")
    os.environ["SKYSTRIKER_LIVE_LUA"] = "1"
    summary = dict(grading="alter-survival-v2", scorer=sha(Path(__file__)), bot=sha(BOT), deck=sha(TRAINING_DECK), server=sha(cfg.server),
                   scripts=sha(inputs / "script.zip"), db=sha(inputs / "cards.cdb"),
                   noShuffle=False, training=False, planned=GATES + LV3, games=cfg.games, stages=[])
    report(cfg, summary)
    with ThreadPoolExecutor(max_workers=cfg.workers) as pool:
        for target in GATES + LV3:
            check(sha(BOT) == summary["bot"] and sha(TRAINING_DECK) == summary["deck"], "Build changed")
            games = list(pool.map(lambda i: duel(cfg, target, i), range(1, cfg.games + 1)))
            hits = sum(g["passed"] for g in games)
            valid = all(g["status"] == "passed" for g in games)
            check(sha(BOT) == summary["bot"] and sha(TRAINING_DECK) == summary["deck"], "Build changed")
            minimum = cfg.games if target in GATES else 3 * cfg.games // 4
            verdict = "INVALID" if not valid else "PASS" if hits >= minimum else "FAIL"
            summary["stages"].append(dict(target=target, games=games, hits=hits, minimum=minimum, verdict=verdict, metrics=metrics(games)))
            report(cfg, summary)
            print(target, hits, "/", cfg.games, verdict, flush=True)
            if not valid or (target in GATES and verdict != "PASS"):
                return 2 if not valid else 1
    return int(any(s["verdict"] != "PASS" for s in summary["stages"]))


if __name__ == "__main__":
    raise SystemExit(main())
