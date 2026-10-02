# Windows integration (local development only)

Unity 6000.5.9f1; Windows64 development. No XR packages: this is keyboard Windows training, not verified headset VR. Entry: `RoadSenseTrainingScene`. RoadCarController is the only active vehicle controller. Original inactive facility/cameras remain inactive; preserved actors/triggers/routes are reparented only. No protocol registration or production DB access.

## Run/check/build

```
python Tests/security_check.py
python Tests/runtime_check.py
python Tests/network_check.py
python Tests/config_check.py
dotnet run --project Tests/CoreCheck/CoreCheck.csproj
"C:/Program Files/Unity/Hub/Editor/6000.5.9f1/Editor/Unity.exe" -batchmode -nographics -projectPath C:/RoadSense-VR -runTests -testPlatform EditMode -testResults C:/RoadSense-VR/IntegrationTestResults/editmode-final.xml -logFile C:/RoadSense-VR/IntegrationTestResults/editmode-final.log
"C:/Program Files/Unity/Hub/Editor/6000.5.9f1/Editor/Unity.exe" -batchmode -nographics -quit -shaderCompilerProcessCount 1 -projectPath C:/RoadSense-VR -executeMethod RoadSenseWindowsBuild.Build -logFile C:/RoadSense-VR/IntegrationTestResults/build.log
```

Output `C:/Users/zamqt/RoadSenseIntegrationBuild/RoadSenseVR.exe`. Build only after passing tests. Initial highly parallel FXC shader compilation crashed; retry limits shader compiler process count. No package/render-pipeline upgrades.

## Manual operation

Open training scene, Play. HUD chooses `pedestrian`, `violation`, `blind-access`; Start challenge. W/S accelerate/reverse, A/D steer, Shift brake, Space handbrake, R reset/cancel. Trigger enters activate actors only; never count as completion. Terminal states freeze driving and show objectives/error/upload status. Practice results never upload. Reset cancels an active session; fresh website launch required for another server session.

## Provisional assessment, not clinical/safety certification

Configurable `AssessmentCriteria`: stop <=1 km/h held >=1 second; blind approach <=10 km/h and held stop within 6 m *before emergence*; brake reaction <=2000 ms; timeout 90 seconds. Pedestrian trigger precedes crossing by 12 m; blind-access trigger precedes emergence line by 13 m, using existing route positions. Brake reaction measured after activation; stop before hazard. Signal begins red, stop within 6 m of line, wait, cross on green. Collision (non-ground contact), crossing before required stop, red crossing, excessive speed, missed pre-emergence stop, late/unmeasured braking, timeout fail explicitly. No automatic success on trigger activation. Backend supplies scenario/criteria on redemption; missing/invalid criteria rejected. Scene usability/vehicle route placement needs visual drive-through verification; unit tests cannot certify realism.

## Launch/session

Strict `roadsensevr://launch?sessionId=<opaque>&launchToken=<base64url>`; rejects duplicate/unknown fields, arbitrary scene/API, paths, fragments, percent-encoded ambiguity. IDs `[A-Za-z0-9_-]{1,128}`, credentials same alphabet 16..512. No raw URI/token command-line or logging. Parent launcher must atomically write a current-user ACL-protected, transient `launch.inbox` to `%USERPROFILE%/AppData/LocalLow/DefaultCompany/RoadSense-VR/launch.inbox`, then launch executable without credentials. Client reads/deletes inbox. Launcher/ACL/protocol registration intentionally external, not implemented here.

Development API fixed `http://127.0.0.1:5001/demo-roadsense/us-central1/api`, HTTP allowed development only. Release requires explicit HTTPS `SessionClient.productionApi`; runtime component currently leaves it empty, so production networking fails closed until configured in bootstrap. Launch input cannot change API. Redeem POST `/game-sessions/:id/redeem-launch` body `{launchToken}`. Response `{sessionId,scenarioId,sessionToken,assessment}`. POST `/start`, `/heartbeat`, `/result` carry Bearer sessionToken. Server owns score. Client does not contact Firebase directly.

Final body: submissionId, status COMPLETED/FAILED/CANCELLED, durationSeconds, reactionTime milliseconds/null, errorsCount, objectivesCompleted, objectivesTotal, approachSpeed km/h, resultDetails, resultVersion 1. Repeated result upload preserves exact ID/body. Server must atomically enforce idempotence. Redeem uses single-use token; lost redemption response requires fresh website launch (not unsafe credential replay). Start/heartbeat safe retries require backend session-state idempotence.

Pending result+ephemeral session credential protected by Windows DPAPI current user; atomic temporary-file move/replace. Queue under persistentDataPath/pending-results; retry button/startup retries, successful acceptance removes entry, locally expires credential after 24 h on retry. No launch token or permanent credential persisted. Shutdown during driving is not falsely completed; backend timeout must resolve abandoned sessions. Queue is encrypted, not a trusted score source. Server must still validate all fields.

## Security/history

Private AI key removed, provider transport removed; compatibility callback returns empty string with disabled warning. FirebaseTest compiled only with `UNITY_EDITOR && ROADSENSE_ENABLE_FIREBASE_DIAGNOSTIC`, off by default. Secret scan reports counts only. Historical exposure remains: 1 inspected revision, 1 exposed revision. Revoke/rotate compromised key outside this project; no history rewrite/public distribution/commit performed.
