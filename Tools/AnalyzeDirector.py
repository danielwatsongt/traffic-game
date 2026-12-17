"""Summarize DensityQA F9 exports or --diagnostics TrafficBench traces.

Use one input per trial. Each group pools all files of the same target density.
Keep routes, driver policies, intervention settings and observation lengths
separate when comparing. Durations are simulated seconds, never causal delay.
"""
import argparse
import collections
import csv
from pathlib import Path

Counter = collections.Counter
TICK = 0.05


def read_trace(path):
    lines = path.read_text(encoding="utf-8-sig", errors="replace").splitlines()
    headers = [line for line in lines if line.startswith("DENSITY v1 ")]
    if len(headers) != 1:
        raise ValueError(f"{path}: expected one DENSITY v1 summary, got {len(headers)}")
    header = dict(field.split("=") for field in headers[0].split()[2:])
    summary = Counter({k: int(v) for k, v in header.items() if k not in
                       ("seed", "target", "arrivedTick", "occupied", "preparing")})
    for key in ("occupied", "preparing"):
        bins = list(map(int, header[key].split(",")))
        if sum(bins) != summary["ticks"]:
            raise ValueError(f"{path}: {key} histogram mismatch")
        summary[key + "Full"] = bins[-1]
        summary[key + "Ticks"] = sum(n * value for n, value in enumerate(bins))
    stats = collections.defaultdict(Counter)
    reasons = collections.defaultdict(Counter)
    for line in lines:
        if line.startswith("DECISIONS "):
            _, power, *fields = line.split()
            values = dict(field.split("=") for field in fields)
            group = values.pop("group")
            stats[(group, power)].update({k: float(v) for k, v in values.items()})
        elif line.startswith("REJECT "):
            _, power, n, reason = line.split(" ", 3)
            reasons[power][reason] += int(n)
        elif line.startswith("QUEUES "):
            summary.update({k: int(v) for k, v in (f.split("=") for f in line.split()[1:])})
    for (_, power), row in stats.items():
        if row["ranked"] + sum(reasons[power].values()) != row["checks"]:
            raise ValueError(f"{path}: incomplete decision accounting for {power}")
    return header, summary, stats, reasons


def export_csv(paths, destination):
    """Save counts by trial and power. Preserve the original first-blocker categories."""
    rows = []
    for path in paths:
        h, summary, stats, reasons = read_trace(path)
        for (group, power), r in sorted(stats.items()):
            counts = reasons[power]
            rows.append(dict(trace=path.stem, seed=h["seed"], target=h["target"],
                             ticks=summary["ticks"], group=group, power=power,
                             **{k: int(v) if v.is_integer() else v for k, v in r.items()},
                             groupBusy=counts["Group busy"], capacity=counts["Concurrency cap"],
                             preparationCap=counts["Preparation cap"], probability=counts["Probability"],
                             noProposal=int(r["evaluated"] - r["proposed"]),
                             outranked=int(r["ranked"] - r["reserved"])))
    if not rows:
        raise ValueError("No power assessments in the selected logs")
    with destination.open("w", newline="", encoding="utf-8") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def export_encounters(paths, destination):
    """One record per reservation. Windows overlap and cannot be summed as delay."""
    rows = []
    for path in paths:
        header, _, powers, _ = read_trace(path)
        lines = path.read_text(encoding="utf-8-sig", errors="replace").splitlines()

        def fields(line):
            return dict(part.split("=", 1) for part in line.split()[1:])

        start = next((fields(line) for line in lines if line.startswith("START tick=")), None)
        summary = next((fields(line) for line in lines if line.startswith("OBSERVATIONS tick=")), None)
        if not start or not summary:
            raise ValueError(f"{path}: expected a build with encounter diagnostics")
        events = [fields(line) for line in lines if line.startswith("ENCOUNTER id=")]
        if len(events) + int(summary["droppedRecords"]) < sum(p["reserved"] for p in powers.values()):
            raise ValueError(f"{path}: missing encounter records")
        if int(summary["droppedRecords"]):
            print(f"{path}: earlier records discarded, results are partial")
        for e in sorted(events, key=lambda row: int(row["id"])):
            def duration(first, last):
                a, b = int(e[first]), int(e[last])
                return "" if a < 0 or b < a else round((b - a) * TICK, 2)

            rows.append(dict(trace=path.stem, seed=header["seed"], target=header["target"],
                             **{"initial_" + k: v for k, v in start.items()}, **e,
                             staging_s=duration("reserved", "started"),
                             to_exposure_s=duration("reserved", "exposed"),
                             approach_s=duration("near", "exit"),
                             slowed_s=round(int(e["slowTicks"]) * TICK, 2),
                             stopped_s=round(int(e["stoppedTicks"]) * TICK, 2),
                             pre_contact_s=round(int(e["preContactTicks"]) * TICK, 2)
                             if "preContactTicks" in e else "",
                             pre_contact_stopped_s=round(int(e["preContactStopped"]) * TICK, 2)
                             if "preContactStopped" in e else "",
                             recovery_s=duration("slowAt", "recovered")))
    if not rows:
        raise ValueError("No encounter reservations in the selected runs")
    with destination.open("w", newline="", encoding="utf-8") as stream:
        # Earlier F9 exports have no pre-contact fields. Preserve unknowns as
        # empty cells regardless of which build is first in a comparison.
        columns = dict.fromkeys(key for row in rows for key in row)
        writer = csv.DictWriter(stream, fieldnames=list(columns))
        writer.writeheader()
        writer.writerows(rows)


def report(paths):
    totals = collections.defaultdict(Counter)
    per_power = collections.defaultdict(lambda: collections.defaultdict(Counter))
    blocks = collections.defaultdict(lambda: collections.defaultdict(Counter))
    for path in paths:
        h, summary, stats, reasons = read_trace(path)
        n = int(h["target"])
        totals[n].update(summary)
        for key, row in stats.items():
            per_power[n][key].update(row)
        for key, counts in reasons.items():
            blocks[n][key].update(counts)
        arrival = float(h["arrivedTick"]) * TICK
        print(f"{path.name}: seed={h['seed']} n={n} time={summary['ticks']*TICK:.2f} "
              f"firstArrival={arrival if arrival >= 0 else 'unknown'} stopped={summary['stopped']*TICK:.2f} "
              f"unmatched={summary['unmatched']*TICK:.2f} samplesLost={summary['droppedSamples']}")

    for n, s in sorted(totals.items()):
        print(f"\n{n} NPCs  {dict(s)}")
        print("power checks evaluated proposed ranked reserved starts exposed exposure_s stage_s blocked_s live_s")
        road = Counter()
        road_blocks = Counter()
        for (group, power), row in sorted(per_power[n].items()):
            if group in ("vehicle", "signal", "character", "demand", "oncoming"):
                road.update(row)
                road_blocks.update(blocks[n][power])
        for key, row in [("RoadSubtotal", road)] + [(p, r) for (_, p), r in sorted(per_power[n].items())]:
            cols = ("checks", "evaluated", "proposed", "ranked", "reserved", "started", "exposed")
            seconds = [row["exposure"]] + [row[k] * TICK for k in ("stageTicks", "blockedTicks", "liveTicks")]
            print(key, *(int(row[k]) for k in cols), *(f"{v:.2f}" for v in seconds))
        print("Road rejections", road_blocks.most_common())
        for power in ("police", "roadblock", "demand", "signal", "restriction", "stall", "filter"):
            print(power, blocks[n][power].most_common())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("traces", type=Path, nargs="+")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--encounters", type=Path, help="Write reservation and observed approach windows as CSV")
    mode.add_argument("--csv", type=Path, help="Write per-trial power counts instead of pooling")
    args = parser.parse_args()
    if args.encounters:
        export_encounters(args.traces, args.encounters)
    elif args.csv:
        export_csv(args.traces, args.csv)
    else:
        report(args.traces)
