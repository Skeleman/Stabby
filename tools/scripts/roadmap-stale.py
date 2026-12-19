"""Advice only: flag ROADMAP.md rows whose status looks stale. Run: python -I tools/scripts/roadmap-stale.py [file] | --self-test"""
import re, subprocess, sys

OPEN = re.compile(r'\b(running|next|queued|waiting|review|in progress)\b', re.I)
DONE = re.compile(r'^\W*(done|merged)\b', re.I)
SHA = re.compile(r'\b(?=[0-9a-f]*\d)[0-9a-f]{7,40}\b')
BRANCH = re.compile(r'\bb/[A-Za-z0-9_.\-]+')


def git_names(*args):
    try:
        out = subprocess.run(['git'] + list(args), capture_output=True, text=True, check=True).stdout
    except Exception:
        return None
    return {l.strip().replace('origin/', '', 1) for l in out.splitlines() if l.strip()}


def flag_rows(lines, merged, existing):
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
        got = flag_rows(rows, {'b/old'}, {'b/live'})
        want = [(3, 'a b/old merged', 'b/old is merged into main'), (5, 'c', 'done or merged without a commit sha')]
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
    flags = flag_rows(lines, merged, existing)
    for n, first, reason in flags:
        print('%d | %s | %s' % (n, first, reason))
    print('%d flagged' % len(flags))


main()
