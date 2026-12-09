using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace Stabby.Game
{
    public static class WorkBudget
    {
        public static int Workers { get; private set; } = math.max(1, System.Environment.ProcessorCount - 1);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Count() => Workers = math.max(1, JobsUtility.JobWorkerCount);

        public static int InFlight(bool ready, float loading, float postReady) => math.max(1, (int)math.ceil(Workers * (ready ? postReady : loading)));
    }
}
