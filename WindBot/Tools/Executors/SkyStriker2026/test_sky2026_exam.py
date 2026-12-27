"""Offline checks for the Sky Striker exam scorer, never used to seed rooms."""
import unittest

from sky2026_exam import GATES, grade, metrics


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
                if opening_target:
                    lines.append(f"own access card={opening_target} zone=Hand previous=0")
        if won:
            lines.append("(1 got damage , LifePoint left = 0)")
        return dict(status="passed", **grade("\n".join(lines), "win" if won else "loss", deck or GATES[0]))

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

    def test_no_unsupported_excuse(self):
        self.assertFalse(self.record(opening_target=9726841)["passed"])
        result = metrics([self.record(engine=True)])
        self.assertIsNone(result["surviveWinRate"])
        self.assertIsNone(metrics([])["otkRate"])


if __name__ == "__main__":
    unittest.main()
