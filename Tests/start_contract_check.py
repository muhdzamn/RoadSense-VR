from pathlib import Path
import re
source=(Path(__file__).resolve().parents[1]/'Assets/_RoadSense/Scripts/Integration/SessionClient.cs').read_text()
body=re.search(r'yield return Post\("/game-sessions/"\+Receipt.sessionId\+"/start",(.*?),Receipt.sessionToken',source).group(1)
assert body=='"{}"', 'Native start must send empty JSON object; backend rejects extra fields'
print('PASS: native start matches strict backend payload')
