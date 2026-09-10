# RoadSense Training Prototype

Open `Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity` and enter Play Mode.

- W/S: forward/reverse, A/D: steering, Space: service brake, R: reset vehicle and hazard scenarios.
- The course is 120 metres long with two 3.5-metre lanes. Drive north in the left lane; the driver seat is on the right.
- Pedestrian and side-access hazards activate once on approach. Reset with R or call TrainingZone.ResetScenario.
- Traffic signals alternate main-road and cross-road phases, with amber and all-red intervals. One oncoming vehicle stops for its signal. This is waypoint traffic, not a general traffic AI system.
- Pedestrians use simple unanimated proxies; replace their visual children with suitable rigged models.
- Hazard approach speed, collisions and junction signal compliance are logged to the Console. This is not a validated scoring or driver-assessment system.
- The modular hierarchy separates roads, junction, hazards, surroundings, driver setup, routes and lighting. Runtime actors and trigger volumes are Inspector-configurable.
- The seated head mount, steering and pedal anchors are integration points only. Install/configure the chosen XR provider and an XR Origin before headset use. Keyboard driving is deliberately simplified, not a calibrated vehicle dynamics model.
- Materials target the current URP project. Imported visuals are combined by material and normalized to metres. Photorealism, traffic-sign compliance and target-headset performance have not been certified.
- Original DrivingScene and existing build settings are preserved. Add this scene to the desired build profile when preparing a build.
