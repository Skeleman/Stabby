using System;

namespace Stabby.Game
{
    public static class ScreenArgs
    {
        public static bool Given(string[] args) => Array.Exists(args, a => a.StartsWith("-screen-", StringComparison.OrdinalIgnoreCase));
    }
}
