using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace SkateRace.Bridge
{
    /// <summary>
    /// SensorBridge.exe --pair
    /// Pairs Wii Balance Boards with Windows. The Windows Bluetooth dialog can't do it because a
    /// Wii device's "PIN" is the PC's own Bluetooth address as raw bytes, which you can't type.
    /// Press the red SYNC button (under the battery cover) and this pairs the board permanently.
    /// </summary>
    static class Pairing
    {
        public static int Run()
        {
            Console.WriteLine("Wii Balance Board pairing");
            Console.WriteLine("  1. Open the battery cover and press the small red SYNC button (the blue light blinks).");
            Console.WriteLine("  2. Keep it blinking: press SYNC again whenever it stops.");
            Console.WriteLine();

            var rp = new BLUETOOTH_FIND_RADIO_PARAMS { dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_FIND_RADIO_PARAMS)) };
            IntPtr findRadio = BluetoothFindFirstRadio(ref rp, out IntPtr radio);
            if (findRadio == IntPtr.Zero)
            {
                Console.WriteLine("No Bluetooth adapter found. Is Bluetooth switched on?");
                return 1;
            }
            BluetoothFindRadioClose(findRadio);

            var ri = new BLUETOOTH_RADIO_INFO { dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_RADIO_INFO)) };
            uint err = BluetoothGetRadioInfo(radio, ref ri);
            if (err != 0) { Console.WriteLine($"Could not read the Bluetooth adapter (error {err})."); CloseHandle(radio); return 1; }

            // PIN for SYNC-button pairing = the PC adapter's address, byte by byte (little-endian).
            var addr = BitConverter.GetBytes(ri.address);
            var pinChars = new char[6];
            for (int i = 0; i < 6; i++) pinChars[i] = (char)addr[i];
            string pin = new string(pinChars);
            Console.WriteLine($"  Bluetooth adapter: {ri.szName}");

            int paired = 0;
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (DateTime.UtcNow < deadline)
            {
                Console.WriteLine("  Searching… (up to 60 s)");
                var sp = new BLUETOOTH_DEVICE_SEARCH_PARAMS
                {
                    dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_SEARCH_PARAMS)),
                    fReturnAuthenticated = true, fReturnRemembered = true, fReturnUnknown = true, fReturnConnected = true,
                    fIssueInquiry = true, cTimeoutMultiplier = 4, hRadio = radio,
                };
                var di = new BLUETOOTH_DEVICE_INFO { dwSize = (uint)Marshal.SizeOf(typeof(BLUETOOTH_DEVICE_INFO)) };
                IntPtr find = BluetoothFindFirstDevice(ref sp, ref di);
                if (find != IntPtr.Zero)
                {
                    do
                    {
                        if (di.szName == null || !di.szName.StartsWith("Nintendo RVL", StringComparison.OrdinalIgnoreCase)) continue;
                        bool isBoard = di.szName.Contains("WBC");
                        Console.WriteLine($"  Found {di.szName} ({(isBoard ? "Balance Board" : "Wii Remote")}) – authenticated: {di.fAuthenticated}, connected: {di.fConnected}");
                        if (di.fAuthenticated && di.fConnected) { paired++; continue; }

                        if (di.fRemembered || di.fAuthenticated)
                        {
                            ulong a = di.Address;
                            BluetoothRemoveDevice(ref a); // clear the half-finished pairing from the Windows dialog
                            Thread.Sleep(500);
                        }
                        uint r = BluetoothAuthenticateDevice(IntPtr.Zero, radio, ref di, pin, 6);
                        if (r != 0) { Console.WriteLine($"    pairing failed (error {r}) – press SYNC again, retrying…"); continue; }
                        Guid hid = new Guid("00001124-0000-1000-8000-00805F9B34FB");
                        r = BluetoothSetServiceState(radio, ref di, ref hid, 1);
                        Console.WriteLine(r == 0 ? "    PAIRED. The board's blue light should now stay on." : $"    paired, but enabling it failed (error {r}) – try again");
                        if (r == 0) paired++;
                    }
                    while (BluetoothFindNextDevice(find, ref di));
                    BluetoothFindDeviceClose(find);
                }
                if (paired > 0) break;
            }
            CloseHandle(radio);

            Console.WriteLine();
            Console.WriteLine(paired > 0
                ? $"Done: {paired} Wii device(s) paired. Now run SensorBridge.exe (wait ~5 s for Windows to finish installing it)."
                : "No Wii Balance Board found. Make sure the light is blinking (press SYNC) and run --pair again.");
            return paired > 0 ? 0 : 2;
        }

        // ---------------- Windows Bluetooth API ----------------
        [StructLayout(LayoutKind.Sequential)]
        struct BLUETOOTH_FIND_RADIO_PARAMS { public uint dwSize; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct BLUETOOTH_RADIO_INFO
        {
            public uint dwSize;
            public ulong address;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
            public uint ulClassofDevice;
            public ushort lmpSubversion;
            public ushort manufacturer;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEMTIME { public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct BLUETOOTH_DEVICE_INFO
        {
            public uint dwSize;
            public ulong Address;
            public uint ulClassofDevice;
            [MarshalAs(UnmanagedType.Bool)] public bool fConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fAuthenticated;
            public SYSTEMTIME stLastSeen;
            public SYSTEMTIME stLastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] public string szName;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            public uint dwSize;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnAuthenticated;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnRemembered;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnUnknown;
            [MarshalAs(UnmanagedType.Bool)] public bool fReturnConnected;
            [MarshalAs(UnmanagedType.Bool)] public bool fIssueInquiry;
            public byte cTimeoutMultiplier;
            public IntPtr hRadio;
        }

        const string Bt = "bthprops.cpl";
        [DllImport(Bt, SetLastError = true)] static extern IntPtr BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS p, out IntPtr phRadio);
        [DllImport(Bt, SetLastError = true)] static extern bool BluetoothFindRadioClose(IntPtr hFind);
        [DllImport(Bt, SetLastError = true)] static extern uint BluetoothGetRadioInfo(IntPtr hRadio, ref BLUETOOTH_RADIO_INFO info);
        [DllImport(Bt, SetLastError = true)] static extern IntPtr BluetoothFindFirstDevice(ref BLUETOOTH_DEVICE_SEARCH_PARAMS p, ref BLUETOOTH_DEVICE_INFO info);
        [DllImport(Bt, SetLastError = true)] static extern bool BluetoothFindNextDevice(IntPtr hFind, ref BLUETOOTH_DEVICE_INFO info);
        [DllImport(Bt, SetLastError = true)] static extern bool BluetoothFindDeviceClose(IntPtr hFind);
        [DllImport(Bt, SetLastError = true)] static extern uint BluetoothRemoveDevice(ref ulong address);
        [DllImport(Bt, SetLastError = true, CharSet = CharSet.Unicode)]
        static extern uint BluetoothAuthenticateDevice(IntPtr hwndParent, IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO info, string passkey, uint passkeyLength);
        [DllImport(Bt, SetLastError = true)]
        static extern uint BluetoothSetServiceState(IntPtr hRadio, ref BLUETOOTH_DEVICE_INFO info, ref Guid service, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    }
}
