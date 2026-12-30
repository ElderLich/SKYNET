"""Use the pinned WindBot expansion in isolated offline checks and opening fixtures."""
from contextlib import contextmanager
import hashlib
import json
from pathlib import Path
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from DeckWorkshop.prepare_runtime import digest, prepare_database


WORKSHOP = ROOT / "DeckWorkshop"
STANDARD = WORKSHOP / "Data/standard"
EXPANSION = WORKSHOP / "Expansions/windbot-prerelease"
DECKS = {"DestinyBoard", "DarkTimeWizard"}


@contextmanager
def database():
    with tempfile.TemporaryDirectory() as work:
        db, _, _ = prepare_database(STANDARD, EXPANSION, Path(work) / "data")
        yield db


def verify_inputs(db, scripts, standard):
    """Match the exact database and every archive member, independent of ZIP compression."""
    if digest(STANDARD / "cards.cdb") != standard["databaseSha256"]:
        raise ValueError("Standard database differs from its provenance")
    with database() as expected:
        if digest(db) != digest(expected):
            raise ValueError("Expected Standard with the pinned WindBot prerelease cards")
    prefix = "Data/standard/scripts/"
    entries = {"script/" + item["path"][len(prefix):]: item["sha256"]
               for item in standard["files"] if item["path"].startswith(prefix)}
    manifest = json.loads((EXPANSION / "provenance.json").read_text(encoding="utf-8"))
    entries.update({"script/" + name: sha for name, sha in manifest["scripts"].items()})
    with zipfile.ZipFile(scripts) as archive:
        if len(archive.infolist()) != len(entries) or set(archive.namelist()) != set(entries):
            raise ValueError("Expected Standard scripts with the pinned WindBot prerelease cards")
        for name, sha in entries.items():
            if hashlib.sha256(archive.read(name)).hexdigest() != sha:
                raise ValueError("Script differs from its provenance: " + name)
