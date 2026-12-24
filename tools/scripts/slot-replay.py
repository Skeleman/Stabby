#!/usr/bin/env python3
"""Replays recorded job arrivals through a slot rule: python -I slot-replay.py [--since YYYY-MM-DD[ HH:MM]] [--csv file] [--rules a,b] [--alone names] [--loop closed] [--count YYYY-MM-DD[ HH:MM]] [--each 1].

Reads stabby-checks.csv (time, branch, mode, gen, wait s, run s, fail, why, kind, peak GB, class, commit peak, ..., cores)
and steps second by second: each job arrives when it did, polls like slot-lock.sh, starts when the rule lets it and runs its recorded
time, stretched when the running jobs want more cores than the machine has (from fit on a merge check gets its cores first). Prints total,
median and p90 wait per rule and per size, the stretched run time, the least free memory and how many checks started with a reduced heap.
Rules: fault (before b/slot-need: a queued job's whole requirement counted as its growth), two (two slots, a merge check or --alone job
alone, a waiting one holds all others), fit (memory and cores decide, merges share), order (fit, and a job passes an older one only if that
delays it by nothing, as older_first in slot-lock.sh), mean (order, but it books the mean cores of the last 5 runs and not the highest, and
a job past its record has half its age left and not nothing), good (mean, but only runs that ended well count; slot-lock.sh today).
--predict picks what fit and later rules know of a job beforehand: key (last 5 of its full kind, as slot-lock.sh; rows before 12-22 lack the
command detail and use branch), branch (last 5 of its kind on its branch), kind (last 5 of its kind), own (its true peak, the best any
history can do). --alone names the jobs that run alone, the others marked alone share; without it all do, although --alone has been for
frame and GPU timing only since 12-23.
The recorder before b/cycle-time lost the children of jobs started through a script and wrote about 0.1 GB for them. fault and two saw
that number, so they still decide by it here, but the memory such a job really takes is estimated with --blind; fit skips such rows.
--count counts only jobs that arrived from a time on (--since still warms up the queue), and --each 1 lists every counted job."""
import argparse
import collections
import datetime
import heapq
import os
import subprocess

CORES = {"check": 12, "merge": 14, "daily": 14, "bake": 4, "pins": 6, "capture": 3, "alone": 4, "sweep": 8}
FULL_REST, FLOOR, LIGHT = 2.0, 8.0, 0.1


class Job:
    __slots__ = ("arrive", "branch", "mode", "kind", "run", "wait", "peak", "cores", "key", "start", "left", "need", "end", "next", "gap", "apart", "known", "cut", "seen", "blind", "waited", "book", "good")


def cores_of(kind):
    return next((c for k, c in CORES.items() if k in kind), 2)


def load(path, until, ncores, blind, alone=""):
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
            if j.mode == "alone" and alone and not any(a in p[8] for a in alone.split(",")):
                j.mode = "adhoc"
            j.book = float(p[16]) if len(p) > 16 and p[16] else 0.0
            j.good = p[6] == "0"
            j.key, j.kind = (p[8] if ":" in p[8] or j.book else ""), p[8].split(":")[0] or p[2]
            j.peak = max(float(p[9] or 0), float((p[11] if len(p) > 11 else "") or 0))
            j.cores = j.book or cores_of(j.kind)
            j.seen, j.waited = j.peak, wait
            j.blind = j.peak < 0.3 and j.run >= 30 and not j.book
            jobs.append(j)
    known = collections.defaultdict(list)
    for j in jobs:
        if j.run >= 30 and not j.blind:
            known[j.kind].append(j.peak)
    everything = [x for v in known.values() for x in v]
    for j in jobs:
        if j.blind:
            j.peak, j.cores = pct(known[j.kind] or everything, blind), max(j.cores, ncores / 4)
    jobs.sort(key=lambda j: j.arrive)
    return [j for j in jobs if j.arrive < until]


class History:
    def __init__(self, rule, ncores):
        self.raw, self.mean, self.good, self.ncores = rule in ("two", "fault"), rule in ("mean", "good"), rule == "good", ncores
        self.rows = collections.defaultdict(lambda: collections.deque(maxlen=5))

    def add(self, j):
        if self.good and not j.good:
            return
        for k in (("kind", j.kind), ("branch", j.kind, j.branch), ("key", j.key)):
            self.rows[k].append((j.seen if self.raw else j.peak, j.run, j.book))

    def ask(self, j, how):
        """The highest peak, the longest run and the booked cores of the last runs, and whether there was one."""
        if how == "own":
            return j.peak, j.run, j.cores, True
        own = ("key", j.key) if how == "key" and j.key else ("kind", j.kind) if how == "kind" else ("branch", j.kind, j.branch)
        r, guess = self.rows.get(own) or self.rows.get(("kind", j.kind)), self.ncores // (2 if scaled(j) else 4)
        if not r:
            return 12.0, 600.0, guess, False
        c = [x[2] for x in r if x[2]]
        return max(x[0] for x in r), max(x[1] for x in r), int((sum(c) / len(c) if self.mean else max(c)) + 0.95) if c else guess, True


class Machine:
    def __init__(self, ram, other, ncores, headroom):
        self.ram, self.other, self.ncores, self.head = ram, other, ncores, headroom


def used(j, raw=False):
    ramp = max(1.0, 0.5 * j.run)
    return (j.seen if raw else j.peak) * min(1.0, (j.run - j.left) / ramp)


def scaled(j):
    return j.kind.startswith(("check", "merge", "daily"))


def decide(rule, j, running, waiting, raw, m, now):
    """The need to record when j may start now, else None."""
    if any(r.branch == j.branch for r in running):
        return None
    if any(r.mode == "alone" for r in running) or (j.mode == "alone" and running):
        return None
    free = m.ram - m.other - sum(used(r) for r in running)
    grow = sum(max(0.0, r.need - used(r, raw)) for r in running)
    peak, run, cores, known = j.known
    if rule in ("two", "fault"):
        if any(r.mode == "merge" for r in running) or len(running) >= 2:
            return None
        if j.mode not in ("merge", "alone") and any(w.mode in ("merge", "alone") and w is not j for w in waiting):
            return None
        if scaled(j):
            if not known or free >= peak + grow + m.head:
                return peak
            heap = min(24, int(free - grow - m.head - FULL_REST))
            return heap + FULL_REST if heap >= FLOOR else None
        if not running:
            return peak
        if not known:
            return peak if free >= peak else None
        need = peak + grow + m.head
        return (need if rule == "fault" else peak) if free >= need else None
    first = ("merge", "alone") if rule == "fit" else ("merge",)
    ahead = [w for w in waiting if w is not j and w.mode in first]
    gone = run <= max((r.start + r.known[1] - now for r in running), default=0)
    if j.mode not in first and ahead and (not gone or ahead[0].mode == "merge" and peak > 2):
        return None
    light = cores <= m.ncores * LIGHT and gone
    if len(running) >= 2 and j.mode != "merge" and not light and sum(r.known[2] for r in running) + cores > m.ncores:
        return None
    if not running and not scaled(j):
        return peak
    if free >= peak + grow + m.head:
        return peak
    if scaled(j):
        heap = min(24, int(free - grow - m.head - FULL_REST))
        return heap + FULL_REST if heap >= FLOOR else None
    return None


def turn(j, need, running, waiting, m, now, mean):
    """Whether j starting now delays no job that came before it."""
    def left(r):
        rest = r.start + r.known[1] - now
        return rest if rest > 0 else (now - r.start) / 2 if mean else 0
    ends = sorted(running, key=left)
    for o in waiting[:waiting.index(j)]:
        if "merge" in (j.mode, o.mode):
            continue
        need_o, cores = min(o.known[0], FLOOR + FULL_REST) if scaled(o) else o.known[0], o.known[2]
        t, busy, room = 0, sum(r.known[2] for r in running), m.ram - m.other - m.head - sum(max(r.need, used(r)) for r in running)
        for k in range(len(ends) + 1):
            if k:
                r = ends[k - 1]
                busy, room = busy - r.known[2], room + max(r.need, used(r))
                t = max(t, left(r)) if now < r.start + r.known[1] or r.start < o.arrive else t
            rest = ends[k:]
            if not any(r.branch == o.branch for r in rest) and (o.mode != "alone" or not rest) and (len(rest) < 2 or busy + cores <= m.ncores) and (
                    room >= need_o or not rest and not scaled(o)):
                break
        else:
            continue
        beside = "alone" not in (j.mode, o.mode) and o.branch != j.branch and (not rest or busy + cores + j.known[2] <= m.ncores) and room >= need_o + need
        if j.known[1] > t and not beside:
            return False
    return True


def replay(jobs, since, rule, how, m, loop):
    hist = History(rule, m.ncores)
    how = "kind" if hist.raw else how
    due, last = [], {}
    for j in jobs:
        if j.arrive < since:
            if not j.blind or hist.raw:
                hist.add(j)
            continue
        j.end, j.left, j.next = None, j.run, None
        p = last.get(j.branch) if loop == "closed" else None
        last[j.branch] = j
        if p:
            p.next, j.gap, j.apart = j, j.arrive - (p.arrive + p.wait + p.run), j.arrive - p.arrive
        else:
            due.append((j.arrive, id(j), j))
    heapq.heapify(due)
    waiting, running, done = [], [], []
    t = int(due[0][0]) if due else 0
    top, least = 0, m.ram
    while due or waiting or running:
        while due and due[0][0] <= t:
            j = heapq.heappop(due)[2]
            j.arrive = t if loop == "closed" else j.arrive
            j.known = hist.ask(j, how)
            waiting.append(j)
            if j.next and j.next.gap < 0:
                heapq.heappush(due, (j.arrive + j.next.apart, id(j.next), j.next))
        for j in waiting[:]:
            if (t - int(j.arrive)) % 6 and t > j.arrive + 1:
                continue
            need = decide(rule, j, running, waiting, hist.raw, m, t)
            if need is None or rule in ("order", "mean", "good") and not turn(j, need, running, waiting, m, t, hist.mean):
                continue
            j.start, j.need, j.cut = t, need, scaled(j) and need != j.known[0]
            waiting.remove(j)
            running.append(j)
        want = sum(j.cores for j in running)
        first = sum(j.cores for j in running if j.mode == "merge") if not hist.raw else 0
        rate = min(1.0, max(1.0, m.ncores - first) / (want - first)) if want > first else 1.0
        top, least = max(top, len(running)), min(least, m.ram - m.other - sum(used(r) for r in running))
        for j in running[:]:
            j.left -= min(1.0, m.ncores / first) if first and j.mode == "merge" else rate
            if j.left <= 0:
                j.end = t + 1
                running.remove(j)
                hist.add(j)
                done.append(j)
                if j.next and j.next.gap >= 0:
                    heapq.heappush(due, (j.end + j.next.gap, id(j.next), j.next))
        t = max(t + 1, int(due[0][0])) if due and not running and not waiting else t + 1
    return done, top, least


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
    ap.add_argument("--rules", default="fit,order,mean,good")
    ap.add_argument("--predict", default="key", choices=["kind", "branch", "key", "own"])
    ap.add_argument("--alone", default="", help="names like travel.sh,timed-set.sh")
    ap.add_argument("--loop", default="open", choices=["open", "closed"], help="open: recorded arrival times; closed: a branch submits its next job the recorded pause after its last one ended")
    ap.add_argument("--blind", type=float, default=0.9, help="a job over 30 s recorded under 0.3 GB by the old recorder, which lost the children of a script, takes this quantile of its kind's measured peaks")
    ap.add_argument("--count", default="", help="count only jobs that arrived from this time on")
    ap.add_argument("--each", type=int, default=0, help="1 lists every counted job with its recorded wait and its wait under each rule")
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
    until, first = parse(a.until) if a.until else float("inf"), max(since, parse(a.count) if a.count else 0)
    counted = lambda jobs: [j for j in jobs if j.arrive >= first]
    jobs = counted(load(path, until, a.cores, a.blind, a.alone))
    lost = [j for j in jobs if j.blind]
    print(f"{len(jobs)} jobs; {len(lost)} of them ({sum(j.run for j in lost) / 3600:.1f} h of {sum(j.run for j in jobs) / 3600:.1f} h) have no measured memory and are given their kind's {a.blind:.0%} quantile")
    show("recorded", [(g, j.wait, j.run) for j in jobs for g in groups(j)])
    waits = collections.defaultdict(list)
    for rule in a.rules.split(","):
        done, top, least = replay(load(path, until, a.cores, a.blind, a.alone), since, rule, a.predict, m, a.loop)
        show(f"rule {rule}{', predict ' + a.predict if rule not in ('two', 'fault') else ''}, {a.loop} loop, at most {top} at once, at least {least:.0f} GB free, {sum(bool(j.cut) for j in done)} checks reduced",
             [(g, j.start - j.arrive, j.end - j.start) for j in counted(done) for g in groups(j)])
        for j in counted(done):
            waits[(j.branch, j.kind, j.waited, j.run, j.arrive if a.loop == "open" else 0)].append(j.start - j.arrive)
    if a.each:
        print(f"\n  {'arrived':<9}{'branch':<22}{'kind':<20}{'run':>6}{'waited':>8}" + "".join(f"{r:>8}" for r in a.rules.split(",")))
        for j in jobs:
            w = waits[(j.branch, j.kind, j.waited, j.run, j.arrive if a.loop == "open" else 0)]
            print(f"  {datetime.datetime.fromtimestamp(j.arrive):%H:%M:%S} {j.branch:<22}{j.kind:<20}{j.run:>5.0f}s{j.waited:>7.0f}s" + "".join(f"{x:>7.0f}s" for x in w))

if __name__ == "__main__":
    main()
