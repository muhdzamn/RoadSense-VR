"""Run: python Tests/check_road_environment.py"""
import json, math
from pathlib import Path
p=Path(__file__).resolve().parents[1]/'Logs/RoadEnvironment'
if (p/'validation.json').exists():
    d=json.loads((p/'validation.json').read_text())
    assert not d['failures'], '\n'.join(d['failures'])
    assert d['originalObjectsPreserved'] and d['originalScriptsPreserved']
    assert d['treeCount'] > 0 and d['treeCount'] <= 180
    assert d['grassTriangles'] > 0 and d['treeAsset'].endswith('/Models/Props/Tree_01/1.obj')
    assert not (p/'lane-scan.txt').read_text().strip(), 'Driving lane obstruction'
    play=json.loads((p/'play-validation.json').read_text())
    assert play['passed'] and play['cleanupVerified'] and not play['runtimeErrors']
    assert all(s['crossedJoin'] and s['grounded'] for s in play['segments'])
    print('PASS:',d,'Play joins:',len(play['segments']))
else:
    d=json.loads((p/'inspection.json').read_text())
    r=[r for r in d['roots'] if r['name'].startswith('Road_') and not r['name'].startswith('Road_Closed')]
    assert all(abs(math.remainder(v['euler']['y'],90))<.01 for v in r), 'Roads not aligned to shared axes'
    assert all(v['colliders'] for v in r), 'Junction support missing'
    assert any(v['name']=='Grass' for v in d['roots']), 'No grass ground'
