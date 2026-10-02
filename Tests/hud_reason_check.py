from pathlib import Path
s=(Path(__file__).resolve().parents[1]/'Assets/_RoadSense/Scripts/Integration/TrainingSession.cs').read_text()
assert 'GUILayout.Label("Assessment: "+run.Detail)' in s, 'Terminal failure reason hidden; locked car resembles invisible barrier'
print('PASS: assessment failure reason visible in HUD')
