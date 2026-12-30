using System.Globalization;

namespace SafeRD
{
    internal static class PortFeed
    {
        internal const string Path = "/port";
        internal const int WaitMilliseconds = 15000;
        internal static string Query(int known)
        {
            return Path + "?known=" + known.ToString(CultureInfo.InvariantCulture);
        }
    }
}
