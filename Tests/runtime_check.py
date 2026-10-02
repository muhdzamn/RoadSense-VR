from pathlib import Path
import re
p=Path(__file__).resolve().parents[1]
z=(p/'Assets/_RoadSense/Scripts/Training/TrainingZone.cs').read_text()
assert 'GetComponentInParent<RoadCarController>' in z and 'TrainingDriver' not in z, 'zones still use legacy physics'
assert 'completed = true' not in z, 'activation falsely completes challenge'
c=(p/'Assets/_RoadSense/Scripts/Training/RoadCarController.cs').read_text()
assert 'VehicleReset?.Invoke()' in c, 'reset not assessed'
assert 'contact.normal.y < 0.5f' in c, 'ground contact falsely assessed as collision'
t=(p/'Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity').read_text()
for i in [92449774,199706151,1986620499,92449775,199706152,1986620500,240880942,616531670,240880944,616531669]:
 b=re.search(r'^--- !u!\d+ &'+str(i)+r'\n.*?(?=^--- !u!|\Z)',t,re.M|re.S).group()
 assert 'm_Enabled: 1' in b, 'required component disabled: '+str(i)
assert (p/'Assets/_RoadSense/Scripts/Integration/TrainingSession.cs').exists(), 'HUD/scenario routing missing'
print('runtime/scene source checks passed')
