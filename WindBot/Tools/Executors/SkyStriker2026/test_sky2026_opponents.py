"""Offline checks for opponent continuation training. No real opening hands."""
import gzip
from pathlib import Path
import tempfile
import unittest

import sky2026_opponents as learn


def step(i, actor, product, label="デッキから手札に加える", legacy=False, cost=""):
    style, sep = ("", "-step-") if legacy else (" ycs-step--tl", "-")
    return f'''<div class="wp-block-group ycs-step{style}" id="path{sep}{i}">
        {'' if legacy else '<span class="ycs-step__no"></span>'}
        <div class="ycs-effect" data-cid="{actor}"></div>{cost}
        <p><strong class="ycs-rlabel ycs-rlabel--result">結果</strong></p>
        <ul><li><span data-cid="{product}"></span>{label}</li></ul>
        <div class="ycs-board"><span data-cid="999"></span></div></div>'''


class OpponentChecks(unittest.TestCase):
    def setUp(self):
        self.db = {i: (i + 123456, 1) for i in range(1, 10)}

    def test_markup_and_product_tracking(self):
        for legacy in (True, False):
            html = step(1, 1, 2, legacy=legacy) + step(2, 2, 3, "特殊召喚", legacy)
            example = next(learn.routes(html))
            missing = set()
            self.assertEqual(list(learn.examples(example, self.db, missing)),
                             [(1, 0, learn.GAIN, 1), (1, learn.GAIN, learn.DEVELOP, 0)])
            self.assertFalse(missing)

    def test_material_and_cost_have_different_roles(self):
        tag = '<p><strong class="ycs-rlabel ycs-rlabel--{}">素材</strong></p><ul><li data-x="0"><span data-cid="2"></span></li></ul>'
        for role in ("material", "cost"):
            html = step(1, 1, 2) + step(2, 4, 3, "墓地から手札に戻す", cost=tag.format(role))
            result = list(learn.examples(next(learn.routes(html)), self.db, set()))
            self.assertEqual(result, [(1, 0, learn.GAIN, 1), (1, learn.GAIN, learn.RECOVER, 0)])

    def test_no_cross_route_or_distant_credit(self):
        html = step(1, 1, 2) + "".join(step(i, 4, 3) for i in range(2, 5))
        html += step(5, 2, 3) + step(1, 3, 2)
        first, second = learn.routes(html)
        rows = list(learn.examples(first, self.db, set()))
        self.assertEqual(rows[0][-1], 0)
        self.assertEqual(rows[-1][-1], 0)
        self.assertEqual(len(second), 1)
        with self.assertRaises(ValueError):
            list(learn.routes(step(1, 1, 2) + step(3, 2, 3)))

    def test_ambiguous_or_unmapped(self):
        missing = set()
        route = [((1, 2), set(), {1: {3}}), ((1,), set(), {1: {20}}),
                 ((2,), set(), {1: {4}, 2: {5}})]
        self.assertEqual(list(learn.examples(route, self.db, missing)), [])
        self.assertEqual(missing, {20})

    def test_only_same_origin_and_frozen_cache(self):
        xml = b"""<urlset xmlns="https://example.org/">
          <url><loc>https://ygotac.com/one_combo/</loc></url>
          <url><loc>https://ygotac.com/../two_combo/</loc></url>
          <url><loc>https://other.example/one_combo/</loc></url></urlset>"""
        self.assertEqual(learn.discover(xml)[0], ["/one_combo/"])
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            (root / "robots.txt").write_text("User-agent: *\nDisallow: /private_combo/\n")
            (root / "sitemap.xml").write_bytes(xml)
            for index, path in [("combo_list", "one_combo"), ("route_list", "new_route")]:
                (root / (index + ".html.gz")).write_bytes(gzip.compress(f'<a href="/{path}/">'.encode()))
                (root / (path + ".html.gz")).write_bytes(gzip.compress(step(1, 1, 2).encode()))
            cache = learn.Cache(root, offline=True)
            rows, report = learn.extract(cache, self.db)
            self.assertEqual(len(rows), 1)
            self.assertEqual(report["uniqueRoutes"], 1)
            self.assertEqual(len(report["pages"]), 2)
            with self.assertRaises(PermissionError):
                cache.get("/private_combo/")
            self.assertIsNone(cache.http)

    def test_anonymous_smoothed_model(self):
        rows = [("secret-deck", 1, 0, 1, 1)] * 10 + [("other", 1, 2, 1, 0)] * 10
        model = learn.fit(rows)
        self.assertGreater(learn.estimate(model, 1, 0, 1), learn.estimate(model, 1, 2, 1))
        self.assertEqual(learn.estimate(model, 9, 2, 1), 0.5)
        self.assertIsNone(learn.estimate(model, 1, 0, 4))
        self.assertNotIn(b"secret", learn.render(model))
        self.assertEqual(learn.render(model), learn.render(learn.fit(reversed(rows))))
        self.assertEqual(learn.render(learn.fit(rows[:7])), b"ygotac-v1\n")


if __name__ == "__main__":
    unittest.main()
