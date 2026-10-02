"""Source-only security/build regression; never prints secret material."""
from pathlib import Path
import re
root = Path(__file__).resolve().parents[1]
ai = (root / 'Assets/_RoadSense/Scripts/AI/MireldAI.cs').read_text()
assert 'apiKey' not in ai and 'UnityWebRequest' not in ai, 'AI still embeds credentials/provider transport'
fb = (root / 'Assets/Scripts/Firebaase/FirebaseTest.cs').read_text()
assert fb.startswith('#if UNITY_EDITOR && ROADSENSE_ENABLE_FIREBASE_DIAGNOSTIC'), 'Firebase diagnostic not opt-in editor only'
build = (root / 'ProjectSettings/EditorBuildSettings.asset').read_text()
assert 'LoginScene' not in build and 'MainMenuScene' not in build and 'RoadSenseTrainingScene' in build, 'Build entry invalid'
print('security/build source checks passed')
