"""Offline checks for the Sky Striker exam scorer, never used to seed rooms."""
import unittest

from sky2026_exam import GATES, behavior_review, grade, metrics, survival_evidence


class ExamScoring(unittest.TestCase):
    def record(self, won=True, engine=False, timing=5, opening_target=0, deck=None):
        hand = "34433770,30271097,38817296,98338153,98338153"
        lines = ["embedded rules=1"]
        for turn in range(1, timing + 1):
            lines.append(f"turn start={turn} player={(turn-1)%2}")
            lines.append(f"turn state={turn} enemyLP=8000 hand={hand}")
            if turn == 3:
                lines.append("(0 draw 1 card)")
                code = 26077389 if engine else 14558127
                lines.append(f"own draw resolved source=0 hand={hand},{code}")
                lines.append("opening material risk=False")
                if opening_target:
                    lines.append(f"own access card={opening_target} zone=Hand previous=0")
        if won:
            lines.append("(1 got damage , LifePoint left = 0)")
        return dict(status="passed", **grade("\n".join(lines), "win" if won else "loss", deck or GATES[0]))

    def test_review_wins_without_changing_grades(self):
        text = """turn start=1 player=0
main routes=Summon/26077387/RayeSummon,Summon/37351133/RozeSummon
route handler=Summon/37351133/RozeSummon desc=0 committed=True
[SkyStriker2026:RDA] route=Linkage fuel -> Zero > Zero search -> Engage
route handler=Activate/9726840/LinkageEffect desc=0 committed=True
own access card=63288574 zone=MonsterZone previous=0
turn start=2 player=1
[SkyStriker2026:offers] phase=End chain=1 cards=71599345@SpellZone
live result movement=LoseField
Duel finished result: Win"""
        self.assertEqual([x["line"] for x in behavior_review(text)], [3, 6, 8])
        clean = text.replace("63288574", "76072561").replace("/RozeSummon desc", "/RayeSummon desc")
        clean = clean.replace("live result", "route handler=Activate/71599345/PowerEffect desc=0 committed=True\nlive result")
        self.assertEqual(behavior_review(clean), [])

    def test_returned_control_requires_attack_offer(self):
        log = """turn start=2 player=1
review returned control card=99 attacked=False
turn start=3 player=0
(A direct attack!!)
(0 's B attack  1 's Defender)
(Go to Main2)
(0 's A from MonsterZone move to MonsterZone)
review returned control card=99 attacked=False attackOffered=True
(0 's B from MonsterZone move to MonsterZone)
review returned control card=98 attacked=False attackOffered=True
(0 's C from MonsterZone move to MonsterZone)
review returned control card=97 attacked=False attackOffered=True
(0 's D from MonsterZone move to MonsterZone)
review returned control card=96 attacked=False attackOffered=False
review alternative projected=ResolveZeroSearch handler=FinishMainForEnd"""
        self.assertEqual([(r["line"], r["kind"]) for r in behavior_review(log)], [
            (12, "returned control without observed attack"),
            (15, "ended main while waiting for Zero search")])

    def test_review_missed_finish_before_later_win(self):
        log = """turn start=2 player=0
conditional pressure damage=8900 next=attack:76072561>0
chainAdd index=1 player=1 card=70342110 location=SpellZone
(Go to Main2)
turn start=3 player=1
turn start=4 player=0
observed-line lethal damage=2000
(1 got damage , LifePoint left = 0)"""
        self.assertEqual(behavior_review(log), [
            dict(turn=2, line=2, kind="finish interrupted or changed after response")])
        clean = log.replace("player=1 card=", "player=0 card=")
        self.assertIn("without observed response", behavior_review(clean)[0]["kind"])
        self.assertEqual(behavior_review(log.split("(Go to Main2)")[0]), [])

    def test_review_kagari_plan_and_actual_offers(self):
        log = """turn start=3 player=0
[SkyStriker2026:RDA] route=Linkage fuel -> Kagari > recover Linkage > Hayate
route handler=Activate/9726840/LinkageEffect desc=0 committed=True
own access card=63288574 zone=MonsterZone previous=0"""
        self.assertEqual(behavior_review(log), [])
        self.assertEqual(behavior_review(log.replace("63288574", "76072561"))[0]["line"], 4)

    def test_disjoint_denominators(self):
        games = [self.record(), self.record(False), self.record(engine=True, timing=3),
                 self.record(engine=True), {"status": "invalid"}]
        self.assertEqual([g["passed"] for g in games[:4]], [True, False, True, False])
        result = metrics(games)
        self.assertEqual([result[k] for k in ("otkRate", "surviveWinRate", "winRate")], [.25, .5, .75])
        self.assertEqual(result["otherWins"], 1)
        self.assertEqual(result["invalid"], 1)

    def test_later_lethal_does_not_double_count(self):
        recovery = self.record(deck=GATES[2])
        self.assertTrue(recovery["surviveWin"])
        self.assertFalse(recovery["otk"])
        self.assertTrue(self.record(engine=True, deck=GATES[2])["otk"])

    def test_draw_limits_and_single_material(self):
        cards = [34433770, 30271097, 37351134, 20508881, 71599346]
        log = """
(0 draw 1 card)
own draw resolved source=0 hand=98338153
(0 draw 2 card)
own draw resolved source=20508881 hand=30271097,71599346
(0 draw 2 card)
own draw resolved source=71599346 hand=20508881,14558127
opening material risk=False
own access card=37351134 zone=MonsterZone previous=0
(0 's Hayate from Extra move to MonsterZone)
own access card=8491309 zone=MonsterZone previous=0
"""
        self.assertIsNotNone(survival_evidence(log, cards, 2))
        self.assertIsNone(survival_evidence(log, cards, 3))
        self.assertIsNone(survival_evidence(log.replace("False", "True"), cards, 2))
        self.assertIsNone(survival_evidence(log.replace("71599346 hand", "0 hand"), cards, 2))
        self.assertIsNone(survival_evidence(log.replace("14558127", "9726841"), cards, 2))

    def test_no_unsupported_excuse(self):
        self.assertFalse(self.record(opening_target=9726841)["passed"])
        result = metrics([self.record(engine=True)])
        self.assertIsNone(result["surviveWinRate"])
        self.assertIsNone(metrics([])["otkRate"])


if __name__ == "__main__":
    unittest.main()
