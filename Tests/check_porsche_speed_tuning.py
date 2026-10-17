from pathlib import Path

p = Path(__file__).resolve().parents[1]
controller = (p / "Assets/_RoadSense/Scripts/Sim/BeginnerPorsche.cs").read_text()

assert "const float ForwardSpeedLimitKmh = 60f;" in controller
assert "const float DriveMotorTorque = 360f;" in controller
assert "float limit = Drive < 0 ? 15 : ForwardSpeedLimitKmh;" in controller
assert "Drive * DriveMotorTorque" in controller
assert "float limit = Drive < 0 ? 15" in controller
print("PASS: Porsche speed tuning is modestly increased with reverse unchanged")
