"""Read ten distinct flight samples without taking control of the aircraft."""

import time

import krpc


def main():
    with krpc.connect(name="instruments") as conn:
        plane = conn.simple_planes.active_aircraft
        if plane is None:
            raise SystemExit("Start a single-player flight first")
        with conn.add_stream(getattr, plane.flight(), "sample") as read:
            previous = None
            for _ in range(10):
                deadline = time.monotonic() + 5
                with read.condition:
                    while (sample := read()).time == previous:
                        if time.monotonic() >= deadline:
                            raise TimeoutError("Simulation clock stopped")
                        read.wait(timeout=0.5)
                previous = sample.time
                print(
                    f"{sample.time:.2f}s  AGL {sample.surface_altitude:.1f} m  "
                    f"airspeed {sample.true_air_speed:.1f} m/s"
                )


if __name__ == "__main__":
    main()
