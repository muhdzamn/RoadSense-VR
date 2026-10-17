from pathlib import Path
p=Path(__file__).resolve().parents[1]
s=(p/'Assets/_RoadSense/Editor/EnvironmentPopulate.cs').read_text()
d=(p/'Assets/_RoadSense/Editor/RoadSenseCityBuildRequest.cs').read_text()
assert 'PrefabUtility.InstantiatePrefab' in s
assert 'lampu_jalan.prefab' in s
assert 'Assets/_RoadSense/Models/Buildings' in s
assert 'EnvironmentAdded' in s and 'protected.before.txt' in s
assert 'reopened=true' in (p/'Logs/EnvironmentPopulate/validation.txt').read_text()
assert 'case "populate-environment"' in d
print('PASS: environment population tool present')
