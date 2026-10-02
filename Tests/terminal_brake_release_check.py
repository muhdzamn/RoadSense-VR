from pathlib import Path

source = (Path(__file__).resolve().parents[1] / "Assets/_RoadSense/Scripts/Integration/TrainingSession.cs").read_text()
finish = source[source.index("void Finish()"):source.index("void OnVehicleCollision()")]
assert "car.SetDriveInput(0,0,0,false);" in finish, "terminal assessment leaves brake input locked at 100%"
print("PASS: terminal assessment releases brake input")
