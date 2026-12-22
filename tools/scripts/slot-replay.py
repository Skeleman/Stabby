#!/usr/bin/env python3
"""Replays recorded job arrivals through a slot rule: python -I slot-replay.py [--since YYYY-MM-DD[ HH:MM]] [--csv file] [--rules a,b].

Reads stabby-checks.csv (time, branch, mode, gen, wait s, run s, fail, why, kind, peak GB, class, commit peak, ..., cores)
and steps second by second: each job arrives when it did, polls like slot-lock.sh, starts when the rule lets it and runs its recorded
time, stretched when the running jobs want more cores than the machine has (under fit a merge check gets its cores first). Prints total,
median and p90 wait per rule and per size, the stretched run time, and how many checks started with a reduced heap.
Rules: fault (before b/slot-need: a queued job's whole requirement counted as its growth), two (two slots, a merge check or --alone job
alone, a waiting one holds all others), fit (slot-lock.sh now: memory and cores decide, merges share). --predict picks what the fit rule
knows of a job beforehand: kind (last 5 of its kind), branch (last 5 of its kind on its branch, standing in for the command detail that
older rows lack), key (the full kind when it has a detail, like bake:2048, else branch), own (its true peak, the best any history can do)."""
import argparse
import collections
import datetime
import os
import random
import subprocess

CORES = {"check": 12, "merge": 14, "daily": 14, "bake": 4, "pins": 6, "capture": 3, "alone": 4, "sweep": 8}
FULL_REST, FLOOR, LIGHT = 2.0, 8.0, 0.1


class Job:
    __slots__ = ("arrive", "branch", "mode", "kind", "run", "wait", "peak", "own", "mean", "cores", "key", "start", "left", "need", "phase", "end", "prev", "gap", "told", "warm", "fail", "cut")


def cores_of(kind):
    return next((c for k, c in CORES.items() if k in kind), 2)


def load(path, since, until):
    jobs, seen = [], set()
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            p = line.rstrip("\n").split(",")
            if len(p) < 10 or p[7] == "lock":
                continue
            try:
                end = datetime.datetime.strptime(p[0], "%Y-%m-%d %H:%M:%S").timestamp()
                wait, run = float(p[4]), float(p[5])
            except ValueError:
                continue
            same = (p[1], p[2], p[4], p[5], p[7], p[8], int(end) // 30)
            if "killed" in p[7] and same in seen:
                continue
            seen.add(same)
            j = Job()
            j.arrive, j.branch, j.mode, j.wait, j.run = end - run - wait, p[1], p[2], wait, max(run, 1.0)
            j.key, j.kind = (p[8] if ":" in p[8] else ""), p[8].split(":")[0] or p[2]
            j.peak = max(float(p[9] or 0), float((p[11] if len(p) > 11 else "") or 0))
            j.cores = float(p[16]) if len(p) > 16 and p[16] else cores_of(j.kind)
            j.end, j.fail = end, p[6] != "0"
            jobs.append(j)
    jobs.sort(key=lambda j: j.arrive)
    return [j for j in jobs if j.arrive < until], since


class History:
    def __init__(self):
        self.rows = collections.defaultdict(lambda: collections.deque(maxlen=5))

    def add(self, j):
        for k in (("kind", j.kind), ("branch", j.kind, j.branch), ("key", j.key)):
            self.rows[k].append((j.peak, j.run, j.cores))

    def ask(self, j, how):
        if how == "own":
            return j.peak, j.run, j.cores
        keys = {"kind": [], "branch": [("branch", j.kind, j.branch)], "key": [("key", j.key)] if j.key else [("branch", j.kind, j.branch)]}[how]
        for k in keys + [("kind", j.kind)]:
            r = self.rows.get(k)
            if r:
                return max(x[0] for x in r), max(x[1] for x in r), max(x[2] for x in r)
        return None


class Machine:
    def __init__(self, ram, other, ncores, headroom):
        self.ram, self.other, self.ncores, self.head = ram, other, ncores, headroom


def used(j):
    ramp = max(1.0, 0.5 * j.run)
    return j.peak * min(1.0, (j.run - j.left) / ramp)


def scaled(j):
    return j.kind.startswith(("check", "merge", "daily"))


def decide(rule, how, j, running, waiting, hist, m, now):
    """The need to record when j may start now, else None."""
    if any(r.branch == j.branch for r in running):
        return None
    if any(r.mode == "alone" for r in running) or (j.mode == "alone" and running):
        return None
    free = m.ram - m.other - sum(used(r) for r in running)
    grow = sum(max(0.0, r.need - used(r)) for r in running)
    if rule in ("two", "fault"):
        if any(r.mode == "merge" for r in running) or len(running) >= 2:
            return None
        if j.mode not in ("merge", "alone") and any(w.mode in ("merge", "alone") and w is not j for w in waiting):
            return None
        p = hist.ask(j, "kind")
        if scaled(j):
            if p is None or free >= p[0] + grow + m.head:
                return p[0] if p else 12.0
            heap = min(24, int(free - grow - m.head - FULL_REST))
            return heap + FULL_REST if heap >= FLOOR else None
        if not running:
            return p[0] if p else 12.0
        if p is None:
            return 12.0 if free >= 12 else None
        need = p[0] + grow + m.head
        return (need if rule == "fault" else p[0]) if free >= need else None
    p = hist.ask(j, how)
    peak, run, cores = p if p else (12.0, 600.0, 4.0)
    ahead = [w for w in waiting if w is not j and w.mode in ("merge", "alone")]
    if j.mode not in ("merge", "alone") and ahead:
        rest = max((r.start + r.warm - now for r in running), default=0)
        if run > rest or (ahead[0].mode == "merge" and peak > 2):
            return None
    light = cores <= m.ncores * LIGHT and run <= max((r.start + r.warm - now for r in running), default=0)
    if len(running) >= 2 and j.mode != "merge" and not light and sum(r.cores for r in running) + cores > m.ncores:
        return None
    if not running and not scaled(j):
        return peak
    if free >= peak + grow + m.head:
        return peak
    if scaled(j):
        heap = min(24, int(free - grow - m.head - FULL_REST))
        return heap + FULL_REST if heap >= FLOOR else None
    return None


def replay(jobs, since, rule, how, m, loop, seed=1):
    rnd = random.Random(seed)
    hist = History()
    todo = []
    for j in jobs:
        if j.arrive < since:
            hist.add(j)
        else:
            todo.append(j)
    last = {}
    for j in todo:
        j.start = j.end = None
        j.left = j.run
        j.phase = rnd.randrange(6)
        p = last.get(j.branch)
        j.prev = p
        j.gap = (j.arrive - (p.arrive + p.wait + p.run)) if p else 0
        last[j.branch] = j
    waiting, running, done = [], [], []
    pending = collections.deque(todo)
    held = []
    t = int(todo[0].arrive) if todo else 0
    busy = stretch = 0.0
    top = 0
    while pending or waiting or running or held:
        while pending and pending[0].arrive <= t:
            held.append(pending.popleft())
        for j in held[:]:
            if loop == "closed" and j.prev is not None and j.gap >= 0:
                if j.prev.end is None or t < j.prev.end + j.gap:
                    continue
            j.arrive = t if loop == "closed" and j.prev is not None and j.gap >= 0 else j.arrive
            held.remove(j)
            waiting.append(j)
        if loop == "closed":
            while pending and pending[0].prev is not None and pending[0].gap >= 0 and pending[0].prev.end is not None and t >= pending[0].prev.end + pending[0].gap:
                held.append(pending.popleft())
        for j in waiting[:]:
            if (t - int(j.arrive)) % 6 not in (0,) and t > j.arrive + 1:
                continue
            need = decide(rule, how, j, running, waiting, hist, m, t)
            if need is None:
                continue
            j.start, j.need, j.cut = t, need, scaled(j) and need != (hist.ask(j, "kind" if rule in ("two", "fault") else how) or (12.0,))[0]
            p = hist.ask(j, how)
            j.warm = p[1] if p else 600.0
            waiting.remove(j)
            running.append(j)
        want = sum(j.cores for j in running)
        first = sum(j.cores for j in running if j.mode == "merge") if rule == "fit" else 0
        rate = min(1.0, max(1.0, m.ncores - first) / (want - first)) if want > first else 1.0
        top = max(top, len(running))
        for j in running[:]:
            j.left -= min(1.0, m.ncores / first) if first and j.mode == "merge" else rate
            if j.left <= 0:
                j.end = t + 1
                running.remove(j)
                hist.add(j)
                done.append(j)
        busy += bool(running)
        if not running and not waiting and not held and pending:
            t = max(t + 1, int(pending[0].arrive))
        else:
            t += 1
    return done, top


def pct(v, q):
    v = sorted(v)
    return v[min(len(v) - 1, int(q * len(v)))] if v else 0


def groups(j):
    yield "all"
    if j.mode in ("merge", "alone"):
        yield j.mode
    elif j.kind.startswith(("check", "daily")):
        yield "check"
    elif j.run < 30 and j.peak < 1:
        yield "small (<30 s, <1 GB)"
    elif j.run < 120 and j.peak < 3:
        yield "medium (<2 min, <3 GB)"
    else:
        yield "heavy"


ORDER = ["all", "small (<30 s, <1 GB)", "medium (<2 min, <3 GB)", "heavy", "check", "merge", "alone"]


def show(name, rows):
    print(f"\n{name}")
    print(f"  {'jobs':<24} {'n':>5} {'wait h':>7} {'run h':>7} {'median':>7} {'p90':>7} {'max':>7}")
    by = collections.defaultdict(list)
    for g, w, r in rows:
        by[g].append((w, r))
    for g in ORDER:
        if g in by:
            w = [x[0] for x in by[g]]
            print(f"  {g:<24} {len(w):>5} {sum(w) / 3600:>7.1f} {sum(x[1] for x in by[g]) / 3600:>7.1f} {pct(w, .5):>6.0f}s {pct(w, .9):>6.0f}s {max(w):>6.0f}s")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--csv", default="")
    ap.add_argument("--since", default="")
    ap.add_argument("--until", default="")
    ap.add_argument("--rules", default="fault,two,fit")
    ap.add_argument("--predict", default="branch", choices=["kind", "branch", "key", "own"])
    ap.add_argument("--loop", default="open", choices=["open", "closed"], help="open: recorded arrival times; closed: a branch submits its next job the recorded pause after its last one ended")
    ap.add_argument("--other", type=float, default=16.0, help="GB used by everything that is not a job")
    ap.add_argument("--ram", type=float, default=63.3)
    ap.add_argument("--cores", type=int, default=os.cpu_count())
    ap.add_argument("--headroom", type=float, default=0.1)
    a = ap.parse_args()
    path = a.csv
    if not path:
        common = subprocess.run(["git", "rev-parse", "--git-common-dir"], capture_output=True, text=True, check=True).stdout.strip()
        path = os.path.join(common, "stabby-checks.csv")
    parse = lambda s: datetime.datetime.strptime(s, "%Y-%m-%d %H:%M" if " " in s else "%Y-%m-%d").timestamp()
    since = parse(a.since) if a.since else datetime.datetime.now().timestamp() - 3 * 86400
    m = Machine(a.ram, a.other, a.cores, a.ram * a.headroom)
    jobs, _ = load(path, since, parse(a.until) if a.until else float("inf"))
    show("recorded", [(g, j.wait, j.run) for j in jobs if j.arrive >= since for g in groups(j)])
    for rule in a.rules.split(","):
        jobs, _ = load(path, since, parse(a.until) if a.until else float("inf"))
        done, top = replay(jobs, since, rule, a.predict, m, a.loop)
        show(f"rule {rule}{', predict ' + a.predict if rule == 'fit' else ''}, {a.loop} loop, at most {top} at once, {sum(bool(j.cut) for j in done)} checks reduced",
             [(g, j.start - j.arrive, j.end - j.start) for j in done for g in groups(j)])


if __name__ == "__main__":
    main()
