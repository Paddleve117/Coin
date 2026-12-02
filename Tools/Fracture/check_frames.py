"""Check frame budgets and collider readiness from Linux Player -fracture-verify CSVs."""

import argparse
import csv
from pathlib import Path


FRAME_BUDGET_MS = 16.67
CASE_BATCHES = {"single": (6, 0, 0), "five": (12, 12, 6)}


def read_rows(directory, name):
    with (directory / name).open(encoding="utf-8", newline="") as stream:
        return list(csv.DictReader(stream))


def check_run(directory):
    frames = read_rows(directory, "frames.csv")
    impacts = read_rows(directory, "impacts.csv")
    fractures = read_rows(directory, "fractures.csv")
    expected_cases = {f"{kind}-{n}" for kind in CASE_BATCHES for n in range(1, 4)}
    if {row["case"] for row in frames} != expected_cases:
        raise ValueError("expected three single-coin and three five-coin frame windows")

    print(directory)
    over_budget = 0
    for case in sorted(expected_cases):
        window = {int(row["frame"]): row for row in frames if row["case"] == case}
        hits = [row for row in impacts if row["case"] == case]
        results = [row for row in fractures if row["case"] == case]
        batches = CASE_BATCHES[case.split("-")[0]]
        batch_sources = [size // 6 for size in batches]
        impact_frames = {int(row["impact_frame"]) for row in hits}
        if len(hits) != sum(batch_sources) or len(impact_frames) != 1:
            raise ValueError(f"{case}: expected {sum(batch_sources)} simultaneous contacts")
        impact = impact_frames.pop()
        if len(results) != len(hits) or any(
            int(row["shards"]) != 6 or int(row["impact_frame"]) != impact for row in results
        ):
            raise ValueError(f"{case}: expected six fragments per contact")
        ready_delays = sorted(int(row["ready_frame"]) - impact for row in results)
        expected_delays = [offset for offset, count in enumerate(batch_sources) for _ in range(count)]
        if ready_delays != expected_delays:
            raise ValueError(f"{case}: readiness delays {ready_delays}, expected {expected_delays}")

        active = 0
        for offset, generated in enumerate(batches):
            active += generated
            row = window.get(impact + offset)
            if row is None or (int(row["generated"]), int(row["active"])) != (generated, active):
                raise ValueError(f"{case} +{offset}: expected {generated} new and {active} active fragments")
            print(
                f"{case} +{offset} frame={row['frame']} total={row['frame_ms']} "
                f"physics={row['physics_ms_including_contacts']} contact={row['contact_ms']} "
                f"geometry={row['geometry_ms']} "
                f"spawn_cook={row['spawn_and_cook_ms']} pieces={generated}/{active}"
            )

        timings = {frame: float(row["frame_ms"]) for frame, row in window.items()}
        worst_frame = max(timings, key=timings.get)
        over = sum(ms > FRAME_BUDGET_MS for ms in timings.values())
        print(
            f"  samples={len(window)} worst={timings[worst_frame]:.4f} ms"
            f" at {worst_frame - impact:+} over={over} ready=+{max(ready_delays)}"
        )
        over_budget += over
    return over_budget


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directories", type=Path, nargs="+", help="Player output directories")
    args = parser.parse_args()
    over_budget = 0
    for directory in args.directories:
        try:
            over_budget += check_run(directory)
        except (KeyError, OSError, ValueError) as error:
            parser.exit(2, f"{directory}: {error}\n")
    return int(over_budget > 0)


if __name__ == "__main__":
    raise SystemExit(main())
