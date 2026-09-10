# Playable Bugatti Chiron - Real-World Car Mechanics

Open `Assets/_RoadSense/Scenes/RoadSenseTrainingScene.unity`, enter Play mode, and click into the Game view. The `buggati` vehicle is fully playable on the 1km city road network.

## Keyboard Controls

| Key | Action |
| --- | --- |
| **W** | Throttle / Accelerate forward; brake first when reversing |
| **S** | Brake; keep held at standstill to engage Reverse |
| **A / D** | Smooth Ackermann Steering (Speed-Sensitive) |
| **Space** | Rear-Wheel Handbrake (Drift initiation & stationary burnout) |
| **Shift** | Service Foot Brake |
| **C** | Toggle Camera View (Dynamic Chase 3rd-Person / Cockpit 1st-Person) |
| **R** | Reset Car Position & Orientation on the road |
| **T** | Toggle TCS (Traction Control System) |
| **B** | Toggle ABS (Anti-lock Braking System) & ESC (Stability Control) |
| **M** | Toggle Transmission Mode (Automatic 7-DCT / Manual) |
| **E / Q** | Manual Gear Upshift / Downshift (When in Manual Mode) |
| **L** | Toggle Headlights & Taillights |

## Real-World Car Mechanics Implemented

1. **W16 Quad-Turbo Powertrain Simulation**:
   - Realistic torque delivery curve modeling Bugatti's 8.0L W16 quad-turbo engine (1600 Nm peak torque, 900 RPM idle, 6800 RPM max).
   - Dynamic turbocharger boost pressure simulation (up to 1.85 Bar) with spool-up lag and wastegate / blow-off valve flutter on throttle lift.
   - Rev-limiter bouncing with ignition cut and backfire exhaust pops.

2. **7-Speed Dual-Clutch Transmission (7-DCT)**:
   - Ultra-fast gear shifts (140ms shift time) with torque interruption and rev matching.
   - Intelligent automatic shift scheduler with kickdown on aggressive throttle.
   - Manual transmission toggle (`M`) with paddle shift controls (`E`/`Q`).

3. **All-Wheel-Drive (AWD) with Dynamic Torque Vectoring**:
   - 30:70 front-to-rear default torque distribution for agile handling, dynamically vectoring up to 50:50 under hard launch for maximum acceleration traction.

4. **Steering & Suspension Geometry**:
   - True Ackermann steering geometry ensuring the inner wheel turns tighter than the outer wheel.
   - Speed-sensitive dynamic steering ratio (prevents high-speed instability while maintaining tight parking-lot responsiveness).
   - Front and rear anti-roll sway bars to eliminate excessive body roll during high-speed cornering.
   - Aerodynamic drag ($F = \frac{1}{2} C_d \rho A v^2$) and speed-squared downforce for high-speed road holding.

5. **Active Driver Assist Systems**:
   - **ABS (Anti-lock Braking System)**: 15Hz brake pressure modulation preventing wheel lockup and maintaining steerability under panic stops.
   - **TCS (Traction Control System)**: Mitigates drive-wheel spin under hard acceleration.
   - **ESC / ESP (Electronic Stability Control)**: Compares desired yaw rate with actual vehicle angular velocity and applies differential counter-yaw stabilization against spins.

6. **Sensory Effects & Procedural Audio**:
   - Zero-dependency procedural engine audio synthesizer generating combustion firing pulses, cylinder harmonics, turbo whistle, blow-off valve flutter, tire screech on asphalt, and aerodynamic wind rush.
   - Dynamic tire skid trails and tire smoke emission on wheel slip.
   - Working headlights, reactive brake lights (intensifying under deceleration), and reverse lights.

7. **Multi-Mode Camera & Telemetry HUD**:
   - Smooth chase camera with dynamic speed FOV widening (60° to 78°) and collision clipping prevention.
   - Driver cockpit perspective looking over the steering wheel and hood.
   - Comprehensive on-screen dashboard HUD displaying Digital Speedometer (km/h & mph), RPM Tachometer with redline alert, Turbo Boost gauge (Bar), Active Assist badges (ABS, TCS, ESC), Pedal gauges, and Controls overlay.

