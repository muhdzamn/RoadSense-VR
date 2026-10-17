import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
manifest = json.loads((ROOT / "Packages/manifest.json").read_text(encoding="utf-8"))
lock = json.loads((ROOT / "Packages/packages-lock.json").read_text(encoding="utf-8"))

assert "com.unity.multiplayer.center" not in manifest["dependencies"], (
    "Unused Multiplayer Center package reintroduces Unity.Multiplayer.Center.Common compilation failures"
)
assert "com.unity.multiplayer.center" not in lock["dependencies"]
print("PASS: broken unused Multiplayer Center package excluded")
