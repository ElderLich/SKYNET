"""Build a frozen opponent continuation model from public YGOTac route markup."""
import argparse
import collections
import gzip
import hashlib
import http.client
import json
import re
import sqlite3
import time
import urllib.robotparser
import xml.etree.ElementTree as ET
from pathlib import Path

HOST = "ygotac.com"
BASE = "https://" + HOST
AGENT = "WindBotRouteReader/1.0"
LIMIT = 16 * 1024 * 1024
PAGE = re.compile(r"/[a-z0-9_-]+_(combo|route|guide)/")


def save(path, data):
    temp = path.with_suffix(path.suffix + ".part")
    temp.write_bytes(data)
    temp.replace(path)


def discover(data):
    root = ET.fromstring(data)
    urls = {item.text[len(BASE):] for item in root.findall(".//{*}loc")
            if item.text and item.text.startswith(BASE + "/")}
    routes = sorted(x for x in urls if PAGE.fullmatch(x))
    if not routes:
        raise ValueError("No supported route pages in sitemap")
    return routes, sorted(urls - set(routes))


class Cache:
    def __init__(self, directory, offline=False, refresh=False):
        self.path = directory
        directory.mkdir(parents=True, exist_ok=True)
        self.offline = offline
        self.refresh = refresh
        self.http = None
        self.last = 0
        self.delay = 1
        self.policy = urllib.robotparser.RobotFileParser()
        self.policy.parse(self.get("/robots.txt").decode("utf-8-sig").splitlines())
        self.delay = max(self.delay, self.policy.crawl_delay(AGENT) or 0)

    def get(self, url):
        if url != "/robots.txt" and not self.policy.can_fetch(AGENT, BASE + url):
            raise PermissionError("Disallowed " + url)
        file = self.path / (url[1:-1] + ".html.gz" if url.endswith("/") else url[1:])
        if self.offline or (not self.refresh and file.is_file() and
                            time.time() - file.stat().st_mtime < 86400):
            return gzip.decompress(file.read_bytes()) if url.endswith("/") else file.read_bytes()
        for attempt in range(3):
            time.sleep(max(0, self.last + self.delay - time.monotonic()))
            try:
                if self.http is None:
                    self.http = http.client.HTTPSConnection(HOST, timeout=25)
                self.last = time.monotonic()
                self.http.request("GET", url, headers={"User-Agent": AGENT, "Accept-Encoding": "gzip"})
                response = self.http.getresponse()
                if response.status in (403, 429):
                    raise PermissionError(f"Stop on HTTP {response.status} {url}")
                if response.status != 200:
                    raise OSError(f"HTTP {response.status} {url}")
                data = response.read(LIMIT + 1)
                if response.getheader("Content-Encoding") == "gzip":
                    import io
                    with gzip.GzipFile(fileobj=io.BytesIO(data)) as stream:
                        data = stream.read(LIMIT + 1)
                if not data or len(data) > LIMIT:
                    raise ValueError(f"Invalid length {url}")
                data.decode("utf-8")
                if url.endswith("/") and b"</html>" not in data.lower():
                    raise ValueError("Incomplete HTML " + url)
                save(file, gzip.compress(data, mtime=0) if url.endswith("/") else data)
                return data
            except PermissionError:
                raise
            except (OSError, http.client.HTTPException):
                self.http.close()
                self.http = None
                if attempt == 2:
                    raise
                time.sleep(2 ** (attempt + 1))

    def pages(self):
        paths, self.excluded = discover(self.get("/sitemap.xml"))
        # Discover new entries even while the sitemap is catching up.
        choices = set(paths)
        for index in ("/combo_list/", "/route_list/"):
            html = self.get(index).decode("utf-8")
            listed = {s for s in re.findall(r'href="(/[^"#]+)', html) if PAGE.fullmatch(s)}
            if not listed:
                raise ValueError("No routes found in " + index)
            choices.update(listed)
        paths = sorted(choices)
        for index, path in enumerate(paths, 1):
            if index == 1 or index % 10 == 0 or index == len(paths):
                print(index, "/", len(paths), path, flush=True)
            yield path, self.get(path)


# A step may be a timeline entry or a legacy guide block. Never train
# on the surrounding prose, pictures, hover text or final board.
STEP = re.compile(r'<div class="[^"]*\bycs-step(?: ycs-step--tl)?" id="([^"]+?)(?:-step)?-(\d+)">')
CID = re.compile(r'data-cid="(\d+)"')
EFFECT = re.compile(r'class="ycs-effect" data-cid="(\d+)"')
LABEL = re.compile(r'ycs-rlabel--([a-z-]+)"[^>]*>.*?</strong>\s*</p>\s*<ul[^>]*>(.*?)</ul>', re.S)
TAG = re.compile(r"<[^>]+>|《[^》]*》|\s+")
GAIN, DEVELOP, LOAD, RECOVER, SET = range(1, 6)


def family(text):
    # Match the result line only. Do not turn a cost into a predicted payoff.
    if "手札に加" in text or "手札に戻" in text:
        if "墓地" in text or "除外" in text:
            return RECOVER
        if "デッキ" in text:
            return GAIN
    if "召喚" in text and "できる" not in text:
        return DEVELOP
    if "デッキ" in text and "墓地" in text:
        return LOAD
    if "デッキ" in text and "セット" in text:
        return SET
    return 0


def steps(page):
    marks = list(STEP.finditer(page))
    if not marks:
        raise ValueError("No supported steps")
    for i, mark in enumerate(marks):
        block = page[mark.end():marks[i + 1].start() if i + 1 < len(marks) else len(page)]
        block = re.split(r'class="ycs-board|</section>|<h[23]\b', block, 1)[0]
        effects = tuple(dict.fromkeys(map(int, EFFECT.findall(block))))
        used = set(effects)
        outputs = collections.defaultdict(set)
        for label, listing in LABEL.findall(block):
            for row in re.findall(r"<li\b[^>]*>(.*?)</li>", listing, re.S):
                ids = set(map(int, CID.findall(row)))
                if label in ("material", "cost"):
                    used.update(ids)
                if label != "result":
                    continue
                text = TAG.sub("", row)
                kind = family(text)
                if kind:
                    outputs[kind].update(ids)
                elif "発動" in text:
                    used.update(ids)
        yield mark[1], int(mark[2]), effects, used, dict(outputs)


def source_type(flags):
    # Feature order is shared with OpponentSourceType. No opponent ID feature.
    if flags & 1:
        for group, flag in enumerate((0x40, 0x2000, 0x800000, 0x4000000, 0x1000), 2):
            if flags & flag:
                return group
        return 1
    if flags & 2:
        return 8 if flags & 0xE0000 else 7
    return 9 if flags & 4 else 0


def cards(game, database):
    # Use the original printed identity for CIDs, with a verified Standard DB.
    cid_file = game / "Data/CID_Data/data.json"
    records = json.loads(cid_file.read_text("utf-8-sig"))
    db = sqlite3.connect(database.resolve().as_uri() + "?mode=ro", uri=True)
    try:
        types = {row[0]: source_type(row[1]) for row in db.execute("select id, type from datas")}
    finally:
        db.close()
    return {int(cid): (row["id"], types[row["id"]]) for cid, row in records.items()
            if isinstance(row["id"], int) and row["id"] in types and types[row["id"]]}


def routes(page):
    current = []
    previous = None
    for name, number, effects, used, outputs in steps(page):
        if current and (name != previous or number != len(current) + 1):
            yield current
            current = []
        if number != len(current) + 1:
            raise ValueError(f"Missing step before {name}-{number}")
        current.append((effects, used, outputs))
        previous = name
    if current:
        yield current


def examples(route, catalog, missing):
    # The next-step label is based on public use of a product, not just
    # another step in a long guide. Material and cost are valid later uses.
    previous = 0
    for i, (effects, used, results) in enumerate(route):
        for cid in used.union(*results.values()) - catalog.keys():
            missing.add(cid)
        if len(effects) != 1 or len(results) != 1:
            continue
        kind, products = next(iter(results.items()))
        actor = catalog.get(effects[0])
        if actor and products and products <= catalog.keys():
            later = set().union(*(x[1] for x in route[i + 1:i + 4]))
            yield (actor[1], previous, kind, int(bool(products & later)))
        previous = kind


def signature(route):
    trace = [(list(src), sorted(used), sorted((k, sorted(v)) for k, v in out.items()))
             for src, used, out in route]
    return hashlib.sha256(json.dumps(trace).encode()).hexdigest()


def extract(cache, catalog):
    dataset, seen, pages, missing = [], set(), {}, set()
    for url, raw in cache.pages():
        doc = raw.decode("utf-8")
        info = pages[url] = dict(sha256=hashlib.sha256(raw).hexdigest(), steps=0,
                                 routes=0, duplicates=0, examples=0)
        if not STEP.search(doc):
            links = sorted(set(re.findall(r'href="(/[\w-]+_route/)', doc)))
            if not links or "ycs-rlabel" in doc or not url.endswith("_guide/"):
                raise ValueError("No steps or known index in " + url)
            info["references"] = links
            continue
        for route in routes(doc):
            info["steps"] += len(route)
            info["routes"] += 1
            digest = signature(route)
            if digest in seen:
                info["duplicates"] += 1
                continue
            seen.add(digest)
            rows = list(examples(route, catalog, missing))
            info["examples"] += len(rows)
            dataset.extend((url, *row) for row in rows)
        if info["steps"] != doc.count(' ycs-step"') + doc.count('ycs-step__no'):
            raise ValueError("Unexpected markup, check step count in " + url)
    for info in pages.values():
        if set(info.get("references", [])) - pages.keys():
            raise ValueError("Unvisited guide links")
    if not dataset or not any(p.endswith("_combo/") for p in pages):
        raise ValueError("Empty training set or incomplete sitemap")
    return dataset, dict(pages=pages, excluded=cache.excluded, uniqueRoutes=len(seen),
                         unresolvedCids=sorted(missing), examples=len(dataset))


def keys(src, previous, kind):
    return (kind, 0, -1), (kind, src, -1), (kind, src, previous)


def fit(rows):
    counts = collections.defaultdict(lambda: [0, 0])
    for _, source, previous, kind, label in rows:
        for key in keys(source, previous, kind):
            counts[key][0] += label
            counts[key][1] += 1
    model = {}
    for key, (positive, total) in sorted(counts.items()):
        kind, src, previous = key
        if not src:
            rate = (positive + 1) / (total + 2)
        else:
            parent = (kind, src, -1) if previous >= 0 else (kind, 0, -1)
            rate = (positive + 12 * model[parent][0]) / (total + 12)
        model[key] = rate, positive, total
    return model


def estimate(model, src, previous, kind):
    for key in reversed(keys(src, previous, kind)):
        if key in model and model[key][2] >= 8:
            return model[key][0]
    return None


def validate(dataset):
    # Hold out whole pages. Duplicate routes were removed before this split.
    scores = []
    def fold(url):
        return int(hashlib.sha256(url.encode()).hexdigest(), 16) % 5
    for index in range(5):
        training = [r for r in dataset if fold(r[0]) != index]
        if not training:
            continue
        model = fit(training)
        base = sum(r[-1] for r in training) / len(training)
        for url, src, previous, kind, label in dataset:
            if fold(url) != index:
                continue
            pred = estimate(model, src, previous, kind)
            if pred is not None:
                scores.append(((pred - label) ** 2, (base - label) ** 2))
    if not scores:
        raise ValueError("Insufficient held-out coverage")
    return dict(predictions=len(scores), brier=sum(p for p, _ in scores) / len(scores),
                constantBrier=sum(b for _, b in scores) / len(scores))


def render(model):
    lines = ["ygotac-v1"]
    for key, (rate, positive, total) in sorted(model.items()):
        if total >= 8:
            lines.append(" ".join(map(str, (*key, positive, total, round(rate * 1000)))))
    return ("\n".join(lines) + "\n").encode("ascii")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--game", type=Path, required=True)
    p.add_argument("--db", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    mode = p.add_mutually_exclusive_group()
    mode.add_argument("--offline", action="store_true")
    mode.add_argument("--refresh", action="store_true")
    cfg = p.parse_args()
    catalog = cards(cfg.game, cfg.db)
    cache = Cache(cfg.out / "pages", cfg.offline, cfg.refresh)
    dataset, report = extract(cache, catalog)
    report["validation"] = validate(dataset)
    content = render(fit(dataset))
    report["sha256"] = hashlib.sha256(content).hexdigest()
    report["source"] = BASE + "/sitemap.xml"
    report["cidSha256"] = hashlib.sha256((cfg.game / "Data/CID_Data/data.json").read_bytes()).hexdigest()
    report["dbSha256"] = hashlib.sha256(cfg.db.read_bytes()).hexdigest()
    save(cfg.out / "coverage.json", json.dumps(report, indent=2, sort_keys=True).encode())
    save(cfg.out / "opponents.txt", content)
    print(len(report["pages"]), "pages,", report["uniqueRoutes"], "unique routes,",
          len(dataset), "examples,", len(report["unresolvedCids"]), "unresolved CIDs")
    print(report["validation"], report["sha256"])


if __name__ == "__main__":
    main()
