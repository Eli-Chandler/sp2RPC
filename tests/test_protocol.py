"""Run the official client against the real kRPC server with a deterministic simulator."""

import json
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import socket
import subprocess
import threading
import time
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import sp2rpc

ROOT = Path(__file__).resolve().parents[1]


class Simulator(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if self.headers.get("X-Seat-Key") != "pilot" or self.path != "/stream":
            return self.send_error(403)
        self.send_response(200)
        self.end_headers()
        frame = 0
        while True:
            frame += 1
            plane = dict(
                id=0,
                position=[3, 2, 1],
                forward=[1, 0, 0],
                up=[0, 1, 0],
                velocity=[10, 0, 0],
                speed=10,
                altitude=2,
                dead=self.server.dead,
                damage=0,
                command=dict(
                    commandId=42, submittedAt=1.0, appliedAt=1.01, fixedStep=0.01
                ),
                applied=self.server.stick.copy(),
                instruments=dict(
                    altitudeAgl=1,
                    aerodynamicsModel="StandardV1",
                    useOldDragCalculation=False,
                    dragForce=300.5,
                    terrainProfile=[[10, 0, 30], [15, 75, 90], [20, -1, 30]],
                    warning="Locked",
                    incomingMissile=True,
                    partDamage={"3": 1},
                    bodyRates=[1, 2, 3],
                    angularVelocity=[3, 2, -1],
                    acceleration=[0, 0, 0],
                    airVelocity=[0, 0, 10],
                    pitch=0,
                    heading=90,
                    bank=0,
                    angleOfAttack=0,
                    sideslip=0,
                    verticalSpeed=0,
                    gForce=1,
                    thrust=100,
                    fuel=10,
                    guns=[
                        dict(
                            part=4,
                            muzzlePosition=[4, 2, 1],
                            bodyVelocity=[10, 0, 0],
                            spread=0.4,
                            spreadVelocity=4,
                        )
                    ],
                    pistonEngines=[dict(part=5, rpm=2000, active=True, torque=100)],
                    propellers=[
                        dict(part=6, rpm=-1500, forwardThrust=2200, connected=True)
                    ],
                    missiles=[
                        dict(
                            part=3,
                            armed=True,
                            minRange=10,
                            maxRange=1000,
                            angle=15,
                            seeker="IRSeeker",
                            fired=False,
                        )
                    ],
                    selectedWeapon="Missile",
                    weaponNames=["Missile", "Rocket Pod"],
                    weaponAmmo=[1, 7],
                    targetingMode="AirToAir",
                    targetLocked=True,
                    targetLocking=False,
                    targetSelected=True,
                    targetDistance=100,
                    countermeasureAmmo=16,
                ),
            )
            other = dict(
                id=1,
                angularVelocity=[3, 2, -1],
                forward=[1, 0, 0],
                up=[0, 1, 0],
                shooting=True,
                pitch=0,
                heading=90,
                bank=0,
                velocity=[20, 0, 0],
                launch="rocket",
                dead=False,
                position=[13, 2, 1],
                speed=20,
            )
            data = dict(
                session=str(self.server.turn),
                round=self.server.turn,
                seat=self.server.seat,
                phase="fight",
                planes=[plane, other],
                elapsed=frame * 0.02,
            )
            try:
                self.wfile.write(json.dumps(data).encode() + b"\n")
            except OSError:
                return
            time.sleep(0.02)

    def do_POST(self):
        data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        if self.path == "/screenshot":
            self.server.capturing.set()
            if not self.server.resume.wait(3):
                self.send_error(504)
                return
            self.send_response(200)
            self.end_headers()
            self.wfile.write(b"image")
            return
        if self.path != "/control" or data.pop("round") != self.server.turn:
            return self.send_error(400)
        self.server.stick.update(data)
        self.send_response(200)
        self.end_headers()


class Protocol(unittest.TestCase):
    def test_contract(self):
        sim = ThreadingHTTPServer(("127.0.0.1", 0), Simulator)
        sim.stick = dict(roll=0, throttle=0.7)
        sim.turn = 1
        sim.dead = None
        sim.seat = 0
        sim.capturing = threading.Event()
        sim.resume = threading.Event()
        self.addCleanup(sim.server_close)
        threading.Thread(target=sim.serve_forever, daemon=True).start()
        self.addCleanup(sim.shutdown)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        process = subprocess.Popen(
            ["dotnet", ROOT / ".local/publish/SimplePlanesRpc.dll"],
            env=dict(
                os.environ,
                SEAT_KEY="pilot",
                SIMULATOR_URL=f"http://127.0.0.1:{sim.server_port}/",
                RPC_BIND="127.0.0.1",
                RPC_PORT=str(port),
            ),
        )
        self.addCleanup(process.wait, 5)
        self.addCleanup(process.terminate)
        for _ in range(100):
            try:
                with socket.create_connection(("127.0.0.1", port), timeout=0.1):
                    break
            except OSError:
                if process.poll() is not None:
                    self.fail("Server failed to start")
                time.sleep(0.05)
        else:
            self.fail("Server never accepted a connection")
        with sp2rpc.connect(port=port) as c:
            s = c.simple_planes
            for _ in range(60):
                if s.phase == "fight":
                    break
                time.sleep(0.03)
            a = s.active_aircraft
            f = a.flight()
            control = a.control
            with (
                sp2rpc.connect("camera", port=port) as camera,
                ThreadPoolExecutor() as pool,
            ):
                shot = pool.submit(camera.simple_planes.screenshot_from, 30, 15, 40)
                self.assertTrue(sim.capturing.wait(2))
                control.roll = 0.15
                self.assertEqual(sim.stick["roll"], 0.15)
                sim.resume.set()
                self.assertEqual(shot.result(timeout=4), b"image")
            s.request_screenshot(30, 15, 40)
            control.roll = 0.25
            self.assertEqual(sim.stick["roll"], 0.25)
            for _ in range(50):
                if s.screenshot_ready:
                    break
                time.sleep(0.01)
            self.assertEqual(s.read_screenshot(), b"image")
            for pose in [(0, 91, 10), (0, 0, 0), (float("nan"), 0, 1)]:
                for capture in (s.screenshot_from, s.request_screenshot):
                    with self.assertRaisesRegex(ValueError, "Invalid camera pose"):
                        capture(*pose)
            frames = s.ReferenceFrame
            self.assertEqual(
                a.transform_position((13, 2, 1), frames.world, frames.body), (0, 0, 10)
            )
            self.assertEqual(
                a.transform_direction((1, 2, 3), frames.body, frames.world), (3, 2, -1)
            )
            self.assertEqual(s.aircraft[1].angular_velocity(frames.body), (1, 2, 3))
            self.assertTrue(s.aircraft[1].shooting)
            self.assertEqual(s.aircraft[1].heading, 90)
            self.assertEqual(s.aircraft[1].velocity, (20, 0, 0))
            self.assertEqual(f.command_id, 42)
            self.assertAlmostEqual(f.applied_at - f.submitted_at, f.fixed_step)
            self.assertEqual(f.guns[0].muzzle_position, (4, 2, 1))
            self.assertEqual(f.guns[0].spread_velocity, 4)
            self.assertEqual(f.engine_rpm[5], 2000)
            self.assertTrue(f.engine_active[5] and f.propeller_connected[6])
            self.assertEqual(f.propeller_thrust[6], 2200)
            self.assertEqual(s.aircraft[1].launch, "rocket")
            self.assertTrue(f.incoming_missile)
            self.assertEqual(f.aerodynamics_model, "StandardV1")
            self.assertFalse(f.use_old_drag_calculation)
            self.assertEqual(f.drag_force, 300.5)
            self.assertEqual(tuple(f.terrain_profile[1]), (15, 75, 90))
            self.assertEqual(f.sample.terrain_profile[2][1], -1)
            self.assertEqual(f.warning, "Locked")
            self.assertEqual(f.part_damage, {3: 1})
            self.assertEqual(
                a.transform_position((13, 2, 1), frames.world, frames.horizon),
                (0, 0, 10),
            )
            self.assertEqual(a.angular_velocity(frames.body), (1, 2, 3))
            with c.add_stream(getattr, f, "sample") as samples:
                initial = samples()
                self.assertEqual(initial.true_air_speed, 10)
                self.assertEqual(initial.body_rates, (1, 2, 3))
                for _ in range(50):
                    if samples().time > initial.time:
                        break
                    time.sleep(0.01)
                self.assertGreater(samples().time, initial.time)
            other = s.aircraft[1]
            self.assertEqual(other.speed, 20)
            for read in (lambda: other.control, other.flight, lambda: other.damage):
                with self.assertRaisesRegex(RuntimeError, "Private"):
                    read()
            control.set_inputs(0.2, 0.3, -0.4, 0.8, True)
            self.assertEqual(
                sim.stick, dict(pitch=0.2, roll=0.3, yaw=-0.4, throttle=0.8, fire=True)
            )
            self.assertEqual(f.selected_weapon, "Missile")
            self.assertEqual(list(f.weapon_ammo), [1, 7])
            self.assertTrue(f.target_locked)
            self.assertEqual(f.missiles[0].seeker, "IRSeeker")
            self.assertFalse(f.missiles[0].fired)
            self.assertEqual(f.missiles[0].max_range, 1000)
            for prop, key in (
                ("next_target", "nextTarget"),
                ("previous_target", "previousTarget"),
                ("cycle_targeting_mode", "cycleTargetingMode"),
                ("next_weapon", "nextWeapon"),
                ("previous_weapon", "previousWeapon"),
                ("fire_weapon", "fireWeapon"),
            ):
                setattr(control, prop, True)
                self.assertTrue(sim.stick[key])
            control.pod_pitch = 0.25
            self.assertEqual(sim.stick["podPitch"], 0.25)
            control.release()
            self.assertEqual(sim.stick["podPitch"], 0)
            self.assertFalse(sim.stick["fireWeapon"])
            control.roll = 0.3
            for value in (2.0, float("nan")):
                with self.assertRaises((ValueError, RuntimeError, IndexError)):
                    control.roll = value
            self.assertEqual(sim.stick["roll"], 0.3)
            sim.dead = "critical"
            for _ in range(50):
                if not a.alive:
                    break
                time.sleep(0.02)
            with self.assertRaisesRegex(RuntimeError, "no longer alive"):
                control.roll = 0.4
            self.assertEqual(sim.stick["roll"], 0.3)
            sim.dead = None
            sim.seat = 1
            for _ in range(50):
                if s.seat == 1:
                    break
                time.sleep(0.02)
            self.assertEqual(s.active_aircraft.id, 1)
            with self.assertRaisesRegex(RuntimeError, "expired"):
                control.fire = True
            sim.seat = 0
            sim.turn = 2
            for _ in range(50):
                if s.round == 2:
                    break
                time.sleep(0.02)
            with self.assertRaisesRegex(RuntimeError, "expired"):
                control.fire = True
            self.assertEqual(s.active_aircraft.flight().heading, 90)
        with sp2rpc.connect(port=port) as c:
            self.assertEqual(c.simple_planes.round, 2)
