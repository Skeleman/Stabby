using System.Diagnostics;
using Stabby.Lint;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class SlotQueueTests
{
    const string Cases = """
        running tree:seconds left:GB:cores | waiting tree:run seconds:GB:cores | new job tree:run seconds:GB:cores:GB it grows to:child process | outcome
        a:600:20:4 |  | c:900:10:4:20:child | runaway, it grew to 20.0 GB against its record of 10.0 GB
        a:600:20:4 |  | c::::15 | runaway, it grew to 15.0 GB against the 14.0 GB it was let in on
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
        """;

    const string Script = """
        export STABBY_CHECK_FREE_GB=40 STABBY_SLOT_GIVE_UP=0 STABBY_HANG_SEC=1 STABBY_HANG_POLL=0.1
        common=.; say() { :; }; . "$1"; record() { :; }; headroom=6; ncores=24
        gone=99999999; live=(); jobs=(); n=0
        for i in 1 2 3 4; do sleep 300 > /dev/null 2>&1 & live+=($!); done; trap 'kill ${live[*]}; wait' EXIT
        try() {
          local i=0 s=$low t run gb cores at seen pid peak child f; mode=adhoc; merge=0; kind=job:x; mkdir $1; cd $1
          for f in $2; do IFS=: read -r t run gb cores <<< "$f"
            mkdir $s; echo "${live[i]} $((EPOCHSECONDS - 1000)) $t adhoc" > $s/owner; echo "$gb $((run + 1000)) $cores" > $s/plan; s=$low$((++i + 1)); done
          for f in $3; do IFS=: read -r t run gb cores <<< "$f"; at=$i; pid=${live[i++]}; seen=$EPOCHSECONDS; s=adhoc
            case $t in alone|merge) echo "$pid $t $t" > $mwait; s=$t ;; toobig) s=scoped ;; later) at=9999999999999999 ;; dead) pid=$gone ;; stuck) seen=$((seen - 200)) ;; esac
            [ $t = merge ] || echo "$at $seen $t $s $gb $run $cores" > $wait_at$pid; done
          IFS=: read -r ROOT run gb cores peak child <<< "${4// /}"
          case $ROOT in alone) mode=alone ;; merge) mode=merge; merge=1 ;; esac
          [ -n "$run" ] && echo "x,x,x,0,0,$run,0,,$kind,$gb,,$gb,,,,,$cores" > stabby-checks.csv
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
        while IFS='|' read -r running older job _; do n=$((n + 1)); try $n "$running" "$older" "$job" > $n.txt 2>&1 & jobs+=($!); done
        wait ${jobs[*]}; cat $(seq -f %g.txt $n)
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
        return text;
    }
}
