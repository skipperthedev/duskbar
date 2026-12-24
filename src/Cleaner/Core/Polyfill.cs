// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace System.Runtime.CompilerServices { internal static class IsExternalInit; }

namespace Duskbar
{
    internal static class Polyfill
    {
        public static double Clamp(double v, double low, double high) => v < low ? low : v > high ? high : v;
        public static bool Has(this string text, string part) => text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
