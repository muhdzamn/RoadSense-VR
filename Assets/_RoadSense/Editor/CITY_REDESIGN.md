# RoadSense city redesign tools

## Status
Editor tools are authored. A generated scene is only complete after **Build redesigned city** succeeds in Unity, followed by validation and visual/driving review. Source-code compilation alone is not a scene review.

## Use
1. Open `Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity` in Unity 6000.5.9f1, outside Play mode, with no other scenes loaded.
2. Let Unity import/compile the Editor scripts (Assets > Refresh / Ctrl+R).
3. Choose **Tools > RoadSense > City Redesign > Build redesigned city**.
4. The tool saves a separate `Assets/_RoadSense/Scenes/RoadSenseCityRedesign.unity`, retaining the player car and camera. It never saves over the source. Unsaved source edits are also preserved in a separate working-copy scene.
5. Run **Validate Active Scene** and **Capture Review Views** from the same menu. Reports and renders go into `Logs/CityRedesign`.
6. Enter Play mode to test driving: WASD, C for camera, R to reset, Space for handbrake.

## Design
An approximately 1 km environment with an ~800 m road-loop envelope: rounded perimeter, central clockwise roundabout, boulevard, quieter residential streets, compact downtown, commercial frontages, civic campus, a park with a reflecting pool, and service precinct. Existing Malaysian signs and building/tree/lamp prefabs are reused. New material variants and generated mesh assets are isolated in `Assets/_RoadSense/CityRedesignV2`.

## Safety and rebuilding
- Building from the source refuses to overwrite an existing redesign. Open the redesign scene first to rebuild it.
- Rebuilds snapshot the current redesign into `CityRedesignV2/BeforeRebuild*.unity` before regenerating. Generated-root manual edits are replaced; content elsewhere is retained.
- New meshes get unique filenames, keeping snapshots valid. Repeated builds accumulate assets; do not delete assets referenced by backup scenes.
- Shared source materials, prefab assets, terrain, vehicle physics, XR packages, and build settings are not changed.
- `RoadSenseCityBuildRequest` consumes a local one-shot `Temp/RoadSenseCity.command` containing `build`, `validate`, or `capture`. It does not listen on a network or execute arbitrary commands. It removes each request before executing it, and records success/failure in `Logs/CityRedesign/request-result.txt`.

## Validation limits
Static validation samples road support and checks references. It is not a complete collision sweep, road-driving test, screenshot review, or frame-time measurement. The old inactive training systems are not integrated into the new map. No AI traffic or working scored training scenarios are added.
