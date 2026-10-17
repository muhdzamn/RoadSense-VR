import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MAP = ROOT / "Assets/_RoadSense/GMIMap"
SCENE = ROOT / "Assets/Scenes/GMIMapScene.unity"
scene = SCENE.read_text(encoding="utf-8")
road_script = (MAP / "RoadNetworkRenderer.cs").read_text(encoding="utf-8")
camera_script = (MAP / "MapCameraController.cs").read_text(encoding="utf-8")
data = json.loads((MAP / "roads_gmi.json").read_text(encoding="utf-8"))

assert Path(str(SCENE) + ".meta").exists()
assert "m_Name: Main Camera" in scene
assert "m_Name: RoadNetwork" in scene
assert "guid: 3c6ce6d16a8c4f9499b4f2e9a5f1f7cb" in scene
assert "guid: 30c8b5c1c39d45e89df0c7a6356a5ef4" in scene
assert "guid: 2c8adf7b1f9c4c3c9d6b0ed4dbe0ec6d" in scene
assert "class RoadNetworkRenderer" in road_script
assert "using UnityEngine.InputSystem;" in camera_script
assert len(data["roads"]) > 0
print(f"PASS: GMI map layout scene validated ({len(data['roads'])} roads)")
