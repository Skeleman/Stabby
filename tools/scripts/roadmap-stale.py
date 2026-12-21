"""Advice only: flag ROADMAP.md rows whose status looks stale. Run: python -I tools/scripts/roadmap-stale.py [file] | --self-test"""
import re, subprocess, sys

OPEN = re.compile(r'\b(running|next|queued|waiting|review|in progress)\b', re.I)
DONE = re.compile(r'^\W*(done|merged)\b', re.I)
SHA = re.compile(r'\b(?=[0-9a-f]*\d)[0-9a-f]{7,40}\b')
BRANCH = re.compile(r'\bb/[A-Za-z0-9_.\-]+')
AFTER = re.compile(r'\bafter (?:the |b/)?([a-z][a-z \-]{2,30}?) (?:merges|merge|lands)\b', re.I)
ACTIVE = re.compile(r'\b(running|in progress)\b', re.I)
UNMERGED = re.compile(r'\bnot merged\b', re.I)
WORDS = re.compile(r'^\W*(idea|planned|queued|running|merged|done|blocked|now|next|later|open|parked|held|dropped|decided|designed|status|upstream)\b', re.I)
LONG = 300


def git_names(*args):
    try:
        out = subprocess.run(['git'] + list(args), capture_output=True, text=True, check=True).stdout
    except Exception:
        return None
    return {l.strip().replace('origin/', '', 1) for l in out.splitlines() if l.strip()}


def flag_rows(lines, merged, existing, age=None):
    age = age or {}
    flags = []
    for n, line in enumerate(lines, 1):
        if not line.startswith('|'):
            continue
        cells = [c.strip() for c in line.strip().strip('|').split('|')]
        if len(cells) < 2 or set(cells[-1]) <= set('-: '):
            continue
        status = cells[-1]
        reason = None
        if OPEN.search(status):
            for b in BRANCH.findall(status):
                b = b.rstrip('.')
                if b in merged:
                    reason = b + ' is merged into main'
                    break
                if existing is not None and b not in existing:
                    reason = b + ' no longer exists'
                    break
        if reason is None and DONE.search(status) and not SHA.search(status):
            reason = 'done or merged without a commit sha'
        if reason is None and not DONE.search(status):
            for m in AFTER.finditer(status):
                b = 'b/' + m.group(1).strip().lower().replace(' ', '-')
                if b in merged:
                    reason = 'waits on ' + b + ', which is merged'
                    break
        if reason is None and not DONE.search(status):
            for b in BRANCH.findall(status):
                b = b.rstrip('.')
                d = age.get(b)
                if d is None or b in merged:
                    continue
                if UNMERGED.search(status) and d > 7:
                    reason = '%s unmerged for %d days: merge or drop' % (b, d)
                    break
                if ACTIVE.search(status) and d > 2:
                    reason = '%s marked active, no commit for %d days' % (b, d)
                    break
        if reason is None and status and not WORDS.search(status):
            reason = 'status does not start with a status word'
        if reason is None and len(status) > LONG and not DONE.search(status):
            reason = 'status is %d chars: move history to git' % len(status)
        if reason:
            flags.append((n, cells[0][:60], reason))
    return flags


def main():
    if '--self-test' in sys.argv:
        rows = ['| Item | Status |', '|---|---|',
                '| a b/old merged | running (b/old) |',
                '| b | queued (b/live) |',
                '| c | done |',
                '| d b/old in description | next |',
                '| e | merged 12-01 (abc1234) |']
        rows += ['| f | open; after old merges |', '| g | queued (b/live built, not merged) |',
                 '| h | running (b/live) |', '| i | cards 1-2 in |']
        got = flag_rows(rows, {'b/old'}, {'b/live'}, {'b/live': 9})
        want = [(3, 'a b/old merged', 'b/old is merged into main'), (5, 'c', 'done or merged without a commit sha'),
                (8, 'f', 'waits on b/old, which is merged'), (9, 'g', 'b/live unmerged for 9 days: merge or drop'),
                (10, 'h', 'b/live marked active, no commit for 9 days'), (11, 'i', 'status does not start with a status word')]
        if got != want:
            sys.exit('self-test failed: %r' % (got,))
        print('self-test ok')
        return
    path = next((a for a in sys.argv[1:] if not a.startswith('--')), 'ROADMAP.md')
    merged = git_names('branch', '-r', '--merged', 'origin/main') or set()
    existing = git_names('branch', '-a', '--format=%(refname:short)')
    if existing is not None:
        existing = {e.replace('remotes/', '', 1) for e in existing}
    lines = open(path, encoding='utf-8').read().split('\n')
    age = {}
    try:
        out = subprocess.run(['git', 'for-each-ref', '--format=%(refname:short) %(committerdate:unix)', 'refs/remotes/origin'],
                             capture_output=True, text=True, check=True).stdout
        now = int(subprocess.run(['git', 'log', '-1', '--format=%ct', 'origin/main'], capture_output=True, text=True, check=True).stdout)
        for l in out.splitlines():
            name, t = l.rsplit(' ', 1)
            age[name.replace('origin/', '', 1)] = max(0, (now - int(t)) // 86400)
    except Exception:
        pass
    flags = flag_rows(lines, merged, existing, age)
    for n, first, reason in flags:
        print('%d | %s | %s' % (n, first, reason))
    print('%d flagged' % len(flags))


main()
