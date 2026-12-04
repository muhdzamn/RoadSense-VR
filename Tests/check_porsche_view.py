"""Run: python Tests/check_porsche_view.py"""
from pathlib import Path
p=Path(__file__).resolve().parents[1]
controller=(p/'Assets/_RoadSense/Scripts/Sim/BeginnerPorsche.cs').read_text()
setup=(p/'Assets/_RoadSense/Editor/PorscheSetup.cs').read_text()
scene=(p/'Assets/_RoadSense/Scenes/latestscene.unity').read_text()
assert 'cockpit' in controller and 'cKey' in controller, 'Cockpit camera toggle missing'
assert 'root.transform.localScale=Vector3.one*2.5f' in setup, 'Vehicle scale command missing'
assert 'm_LocalScale: {x: 2.5' in scene, 'Saved Porsche scale missing'
print('PASS: Porsche road scale and cockpit view configured')
