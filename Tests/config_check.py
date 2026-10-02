from pathlib import Path
p=Path(__file__).resolve().parents[1]
s=(p/'Assets/_RoadSense/Editor/RoadSenseWindowsBuild.cs').read_text()
assert 'InsecureHttpOption.DevelopmentOnly' in s, 'development emulator HTTP blocked'
assert '-shaderCompilerProcessCount' in (p/'Docs/WindowsIntegration.md').read_text() if (p/'Docs/WindowsIntegration.md').exists() else False, 'build retry instructions missing'
print('configuration checks passed')
