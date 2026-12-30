using System.Net;
using System.Runtime.InteropServices;
using PortWatch.Domain.Models;

namespace PortWatch.Infrastructure.Network;

internal static class TcpProcessTable
{
    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;

    public static void TryEnrich(
        List<PortListener> listeners,
        List<PortConnection> connections,
        IReadOnlyDictionary<int, string> processNames)
    {
        if (!TryReadRows(out var rows))
        {
            return;
        }

        for (var i = 0; i < listeners.Count; i++)
        {
            var listener = listeners[i];
            if (listener.Protocol != PortProtocol.Tcp)
            {
                continue;
            }

            var match = rows.FirstOrDefault(r =>
                r.LocalPort == listener.LocalPort &&
                AddressesMatch(r.LocalAddress, listener.LocalAddress) &&
                r.State == 2);

            if (match.ProcessId <= 0)
            {
                continue;
            }

            listeners[i] = listener with
            {
                ProcessId = match.ProcessId,
                ProcessName = processNames.GetValueOrDefault(match.ProcessId)
            };
        }

        for (var i = 0; i < connections.Count; i++)
        {
            var connection = connections[i];
            var match = rows.FirstOrDefault(r =>
                r.LocalPort == connection.LocalPort &&
                r.RemotePort == connection.RemotePort &&
                AddressesMatch(r.RemoteAddress, connection.RemoteAddress));

            if (match.ProcessId <= 0)
            {
                continue;
            }

            connections[i] = connection with
            {
                ProcessId = match.ProcessId,
                ProcessName = processNames.GetValueOrDefault(match.ProcessId)
            };
        }
    }

    private static bool TryReadRows(out List<TcpRow> rows)
    {
        rows = [];
        var bufferSize = 0;
        var result = GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, true, AfInet, TcpTableOwnerPidAll, 0);
        if (bufferSize <= 0)
        {
            return false;
        }

        var buffer = Marshal.AllocHGlobal(bufferSize);
        try
        {
            result = GetExtendedTcpTable(buffer, ref bufferSize, true, AfInet, TcpTableOwnerPidAll, 0);
            if (result != 0)
            {
                return false;
            }

            var count = Marshal.ReadInt32(buffer);
            var rowPtr = IntPtr.Add(buffer, 4);
            var rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
            for (var i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(rowPtr);
                rows.Add(new TcpRow(
                    new IPAddress(row.LocalAddr).ToString(),
                    ConvertPort(row.LocalPort),
                    new IPAddress(row.RemoteAddr).ToString(),
                    ConvertPort(row.RemotePort),
                    row.State,
                    (int)row.OwningPid));
                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool AddressesMatch(string left, string right)
    {
        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return left is "0.0.0.0" or "::" || right is "0.0.0.0" or "::";
    }

    private static int ConvertPort(uint port) =>
        (int)(((port & 0xFF) << 8) | ((port >> 8) & 0xFF));

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int dwOutBufLen,
        bool sort,
        int ipVersion,
        int tblClass,
        uint reserved);

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRowOwnerPid
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
        public uint OwningPid;
    }

    private readonly record struct TcpRow(
        string LocalAddress,
        int LocalPort,
        string RemoteAddress,
        int RemotePort,
        uint State,
        int ProcessId);
}
