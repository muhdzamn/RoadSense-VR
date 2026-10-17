from pathlib import Path
import json

root = Path(__file__).resolve().parents[1]
scene = root / "Assets/_RoadSense/Scenes/latestscene.unity"
report = root / "Logs/Porsche/appearance.json"
assert scene.exists()
data = json.loads(report.read_text())
assert data["scene"] == "Assets/_RoadSense/Scenes/latestscene.unity"
assert data["rendererCount"] == 5
for name in ("Material_6", "Material_96", "Material_97"):
    text = (root / f"Assets/_RoadSense/Porsche/{name}.mat").read_text()
    assert "RenderType: Transparent" in text
    assert "_Surface: 1" in text
    assert "_ZWrite: 0" in text
for name in ("Material_89", "Material_91"):
    text = (root / f"Assets/_RoadSense/Porsche/{name}.mat").read_text()
    assert "RenderType: Opaque" in text
    assert "_Surface: 0" in text
    assert "_BaseColor: {r: 0.008" in text
print("PASS: Porsche glass is transparent and tire materials are black")
