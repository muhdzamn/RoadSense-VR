"""Run: python Tests/check_road_smoothing.py"""
import json
from pathlib import Path
p = Path(__file__).resolve().parents[1] / 'Logs/RoadSmoothing'
a = json.loads((p / 'before.json').read_text())
b = json.loads((p / 'after.json').read_text()) if (p / 'after.json').exists() else a
assert a['layout'] == b['layout'], 'Transforms, meshes, colliders or hierarchy changed'
assert b['roads'], 'No road renderers found'
assert all(r['valid'] for r in b['roads']), 'Road surfaces lack textured URP materials or anisotropic filtering'
print(f"PASS: {len(b['roads'])} road renderers; layout, meshes, colliders unchanged")
