using Xunit.Sdk;

namespace Stabby.World.Tests;

internal static class MergedChecks
{
    internal static void Step(string name, Action check)
    {
        try { check(); }
        catch (XunitException e) { throw new XunitException($"[{name}] {e.Message}", e); }
    }
}
