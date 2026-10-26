#!/usr/bin/env bash
set -euo pipefail
method="${1:-BuildBaseline}"
case "$method" in
  BuildBaseline|BuildOptimized|BuildRelease) ;;
  *) echo "Usage: bash Tools/build-webgl.sh BuildBaseline|BuildOptimized|BuildRelease" >&2; exit 2 ;;
esac
project='C:/RoadSense-VR'
unity='C:/Program Files/Unity/Hub/Editor/6000.5.9f1/Editor/Unity.exe'
mkdir -p "$project/Logs/WebGLRelease"
cp "$project/Packages/manifest.json" "$project/Logs/WebGLRelease/manifest-before-webgl.json"
cp "$project/Packages/packages-lock.json" "$project/Logs/WebGLRelease/packages-lock-before-webgl.json"
cp "$project/Assets/_RoadSense/Scenes/driving.unity" "$project/Logs/WebGLRelease/driving-before-webgl.unity"
restore() {
  cp "$project/Logs/WebGLRelease/manifest-before-webgl.json" "$project/Packages/manifest.json"
  cp "$project/Logs/WebGLRelease/packages-lock-before-webgl.json" "$project/Packages/packages-lock.json"
  cp "$project/Logs/WebGLRelease/driving-before-webgl.unity" "$project/Assets/_RoadSense/Scenes/driving.unity"
}
trap restore EXIT
python -c "import json; p=r'C:/RoadSense-VR/Packages/manifest.json'; d=json.load(open(p)); d['dependencies'].pop('com.unity.ai.inference',None); open(p,'w').write(json.dumps(d,indent=2)+'\n'); print('WebGL-only exclusion: unused com.unity.ai.inference')"
"$unity" -batchmode -projectPath "$project" -executeMethod "WebGLReleaseBuild.$method" -logFile "$project/Logs/WebGLRelease/${method}.log"
