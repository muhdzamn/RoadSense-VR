"""Run: python Tests/check_porsche.py"""
import json
from pathlib import Path
p=Path(__file__).resolve().parents[1]
assert 'Porsche Player' in (p/'Assets/_RoadSense/Scenes/latestscene.unity').read_text(), 'Permanent Porsche missing from saved scene'
model=json.loads((p/'Assets/_RoadSense/Porsche/model.json').read_text())
assert (p/model['source']).is_file(), 'Existing Porsche source lost'
assert [v['name'] for v in model['groups']]==['Body','FL','FR','RL','RR']
assert all(v['center'][2]>0 for v in model['groups'] if v['name'].startswith('F'))
assert all(v['center'][2]<0 for v in model['groups'] if v['name'] in ('RL','RR'))
d=json.loads((p/'Logs/Porsche/play-validation.json').read_text())
assert d['status']=='passed' and d['passed'] and d['cleanupVerified'], d
assert not d['failures'] and not d['runtimeErrors'], d
print('PASS: saved Porsche; actual keyboard driving, physics, camera, cleanup.',d.get('measurements',{}))
