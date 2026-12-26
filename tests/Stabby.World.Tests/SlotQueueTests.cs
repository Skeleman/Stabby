using System.Diagnostics;
using Stabby.Lint;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class SlotQueueTests
{
    const string Cases = """
        running tree:seconds left, below 0 past its record:GB:cores | waiting tree:run seconds:GB:cores | new job tree:run seconds:GB, with ! of a stopped one:cores of its runs:GB it grows to:child process | outcome
        a:600:20:4 |  | c:900:10+36!:4:20:child | runaway, it grew to 20.0 GB against its record of 10.0 GB
        a:600:20:4 |  | c::::15 | runaway, it grew to 15.0 GB against the 14.0 GB it was let in on
        a:600:15:4 |  | grown:900:5+12!:4:20 | runaway, it grew to 20.0 GB against the 19.0 GB it was let in on
        a:600:17:4 |  | grown:900:5+12!:4 | for 41.0 GB free physical and commit (job:x peak 18 + running jobs' remaining growth 17.0 + headroom 6) beside the checks in a
        a:600:20:4 |  | c:900:10:4:15 | hang, no log output
        a:600:20:4 | b:100:30:4 | c:900:5:4 | for its turn behind b
        a:600:20:4 | b:100:30:4 | c:500:5:4 | starts
        a:600:20:4 | b:100:30:4 | c:900:3:4 | starts
        a:600:20:4 | b:100:30:4 | c | for its turn behind b
        a:600:20:4 | b:100:30:4 | merge:900:5:4 | starts
        a:600:20:4 | merge:100:30:4 | c:500:5:4 | for the merge check waiting in merge
        a:600:20:4 | dead:100:30:4 stuck:100:30:4 toobig:100:50:4 later:100:30:4 | c:900:5:4 | starts
        a:600:20:4 | alone:100:10:4 | c:900:3:4 | for its turn behind alone
         | b:100:10:4 | alone:100:5:4 | for its turn behind b
        b:600:5:4 | b:100:8:4 | c:500:28:4 | starts
        a:600:5:10 d:300:5:8 | b:100:5:12 | c:900:5:4 | for its turn behind b
        a:600:5:8 d:300:5:4 |  | c:900:5:20+4 | starts
        a:-400:20:4 | b:100:30:4 | c:400:5:4 | starts
        a:-400:20:4 | b:100:30:4 | c:600:5:4 | for its turn behind b
        young:-100:20:4 | b:100:30:4 | c:100:5:4 | for its turn behind b
        a:100:20:4 young:-100:5:4 | alone:100:10:4 | c:50:3:4 | starts
        scripts/x.sh+2048_4096+3seeds
        watches out/u.log
        TREND bake 2048 cpu_s: 780 s, median of the last 4 runs 700 s (run a1); merges since a1:
          merges since a1
        TREND bake 2048 peak_gb: 6.8 GB, median of the last 4 runs 6 GB (run a1); merges since a1:
          merges since a1
        TREND bake 2048 violations: 4, median of the last 4 runs 3 (run a2); merges since a2:
          merges since a2
        """;

    const string Script = """
        export STABBY_CHECK_FREE_GB=40 STABBY_SLOT_GIVE_UP=0 STABBY_HANG_SEC=1 STABBY_HANG_POLL=0.1
        common=.; say() { :; }; . "$1"; record() { :; }; git() { echo lane; }; headroom=6; ncores=24
        gone=99999999; live=(); jobs=(); n=0
        for i in 1 2 3 4; do sleep 300 > /dev/null 2>&1 & live+=($!); done; trap 'kill ${live[*]}; wait' EXIT
        try() {
          local i=0 s=$low t run gb cores at age seen pid peak child f; mode=adhoc; merge=0; kind=job:x; cd $1; [ $1 = 1 ] || { gate_on() { :; }; gate_off() { :; }; }
          for f in $2; do IFS=: read -r t run gb cores <<< "$f"; age=1000; [ $t = young ] && age=300
            echo "${live[i]} $((EPOCHSECONDS - age)) $t adhoc" > $s/owner; echo "$gb $((run + age)) $cores" > $s/plan; s=$low$((++i + 1)); done
          for f in $3; do IFS=: read -r t run gb cores <<< "$f"; at=$(((EPOCHSECONDS - 400) * 1000000 + i)); pid=${live[i++]}; seen=$EPOCHSECONDS; s=adhoc
            case $t in alone|merge) echo "$pid $t $t" > $mwait; s=$t ;; toobig) s=scoped ;; later) at=9999999999999999 ;; dead) pid=$gone ;; stuck) seen=$((seen - 200)) ;; esac
            [ $t = merge ] || echo "$at $seen $t $s $gb $run $cores" > $wait_at$pid; done
          IFS=: read -r ROOT run gb cores peak child <<< "${4// /}"
          case $ROOT in alone) mode=alone ;; merge) mode=merge; merge=1 ;; grown) STABBY_JOB_GROWN=1 ;; esac
          [ -n "$run" ] && for f in ${cores//+/ }; do for t in ${gb//+/ }; do s=0; [[ $t = *! ]] && s=1; echo "x,lane,x,0,0,$run,$s,,$kind,${t%!},,${t%!},,,,,$f"; done; done > stabby-checks.csv
          take_slot && why=starts
          for f in $wait_at$owner $wait_at$gone; do [ -e $f ] && why+=", ticket left"; done
          if [ -n "$peak" ]; then
            [ -n "$child" ] && { bash -c 'sleep 300 & echo $! > kid; wait' > /dev/null 2>&1 & HANG_CHILD=$!; until [ -s kid ] || [ $((++i)) = 99 ]; do sleep 0.1; done; }
            echo $((peak << 30)) > $lock/peak; hang_guard hang log; read -r why < hang; why=${why%%;*}; why=${why%% for [0-9]*}
            [ -n "$child" ] && for f in $HANG_CHILD $(cat kid); do kill -0 $f 2> /dev/null && why+=", still running"; done
            [[ $why != runaway* ]] || grep -q "runaway .*${why#*, }$" stabby-slot.log || why+=", not in the log"
          fi
          echo "$2|$3|$4| $why"
        }
        read -r head; echo "$head"
        while IFS='|' read -r running older job _ && [ -n "$job" ]; do rows[++n]=$running; olds[n]=$older; news[n]=$job; s=($running); dirs+=($n ${s[0]:+$n/$low} ${s[1]:+$n/${low}2}); done
        {
          eval "$(sed -n '/^detail() {/,/^}/p' "${1%-lock.sh}.sh")"; detail bash scripts/x.sh --sizes 2048,4096 --seeds 1,2,3
          echo "watches $(log_file unity -logFile out/u.log -quit)$(log_file unity -logFile - -quit)"
          . "${1%slot-lock.sh}trend.sh"; trend_merges() { echo "  merges since $1"; }; spec="cpu_s=7@0.10:s peak_gb=8@0.10:GB violations=9@0:"
          hist=$'d,a1,5,3,2048,100,700,6.0,3\nd,a2,5,3,2048,110,710,6.1,3\nd,a3,5,3,2048,90,690,5.9,3\nd,a4,5,3,2048,500,705,6.0,3'
          TREND_MIN=3 trend "bake 2048" "d,b1,5,3,2048,90,780,6.8,4" b1 $spec <<< "$hist"
          TREND_MIN=3 trend "bake 2048" "d,b2,5,3,2048,900,710,6.2,3" b2 $spec <<< "$hist"
          TREND_MIN=5 trend "bake 2048" "d,b3,5,3,2048,90,780,6.8,4" b3 $spec <<< "$hist"
        } > rest.txt & rest=$!
        mkdir -p ${dirs[*]}; for n in ${!rows[*]}; do try $n "${rows[n]}" "${olds[n]}" "${news[n]}" > $n.txt 2>&1 & jobs+=($!); [ $n -lt 4 ] || wait -n; done
        wait ${jobs[*]} $rest; cat $(seq -f %g.txt $n) rest.txt
        """;

    [Fact]
    public void JobsStartInOrderOfArrivalAndARunawayIsStopped()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("slot-queue-").FullName;
        File.WriteAllText(Path.Combine(root, "run.sh"), Script);
        var bash = Path.GetFullPath(Path.Combine(Run("git", root, "", "--exec-path").Trim(), "../../../bin/bash.exe"));
        var slot = Path.Combine(Linter.FindRepo(AppContext.BaseDirectory), "tools/scripts/slot-lock.sh").Replace('\\', '/');
        Assert.Equal(Cases, Run(bash, root, Cases + "\n", "run.sh", slot).TrimEnd());
        Directory.Delete(root, true);
    }

    static string Run(string exe, string cwd, string input, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = cwd, RedirectStandardInput = true, RedirectStandardOutput = true })!;
        p.StandardInput.Write(input);
        p.StandardInput.Close();
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        CpuMeter.Current?.Add(p.ExitTime - p.StartTime);
        return text;
    }
}
