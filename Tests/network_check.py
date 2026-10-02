from pathlib import Path
p=Path(__file__).resolve().parents[1]
f=p/'Assets/_RoadSense/Scripts/Integration/SessionClient.cs'
assert f.exists(), 'session redemption/upload missing'
s=f.read_text()
for requirement in ['redeem-launch','/start','/heartbeat','/result','Authorization','submissionId','CryptProtectData','CryptUnprotectData','File.Replace','127.0.0.1:5001/demo-roadsense/us-central1/api','https','resultVersion']:
 assert requirement in s, 'missing contract/security requirement: '+requirement
assert 'attempt < 3' in s and 'responseCode >= 500' in s, 'transient request retry missing'
assert 'Debug.Log' not in s, 'network logs may expose credentials'
print('network source checks passed')
