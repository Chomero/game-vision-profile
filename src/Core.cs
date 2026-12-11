// Competitive Display by Chomero
// One click per game: desktop resolution + refresh rate + NVIDIA Digital Vibrance / AMD Saturation,
// and an automatic switch back to the normal settings when the game closes.
//
// Built with the C# 5 compiler that ships with the .NET Framework on Windows (see build.ps1),
// so this file avoids C# 6+ syntax.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Competitive Display by Chomero")]
[assembly: System.Reflection.AssemblyProduct("Competitive Display by Chomero")]
[assembly: System.Reflection.AssemblyCompany("Chomero")]
[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.0.0")]

namespace GameDisplaySwitcher
{
    // =====================================================================
    //  Windows display modes (resolution + refresh rate)
    // =====================================================================
    class Mode
    {
        public int W, H, Hz;
        public bool Unsupported;
        public Mode(int w, int h, int hz) { W = w; H = h; Hz = hz; }
        public bool Same(int w, int h, int hz) { return W == w && H == h && Hz == hz; }
        public override string ToString()
        {
            return W + " x " + H + "   @ " + Hz + " Hz" + (Unsupported ? "   (จอนี้ไม่มีโหมดนี้)" : "");
        }
    }

    static class Display
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int ChangeDisplaySettingsEx(string deviceName, ref DEVMODE devMode, IntPtr hwnd, uint flags, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);

        const int ENUM_CURRENT_SETTINGS = -1;
        const int DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000;
        const uint CDS_UPDATEREGISTRY = 0x1, CDS_TEST = 0x2;
        const int DD_ATTACHED_TO_DESKTOP = 0x1, DD_PRIMARY_DEVICE = 0x4;

        public const int OK = 0, ERR_NO_SUCH_MODE = -100, ERR_READ = -101;

        static DEVMODE NewDevMode()
        {
            var dm = new DEVMODE();
            dm.dmDeviceName = "";
            dm.dmFormName = "";
            dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            return dm;
        }

        /// <summary>Device name of the primary monitor, e.g. \\.\DISPLAY1 (null = let Windows pick).</summary>
        public static string PrimaryDevice()
        {
            var dd = new DISPLAY_DEVICE();
            dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            string firstAttached = null;
            for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & DD_ATTACHED_TO_DESKTOP) != 0)
                {
                    if ((dd.StateFlags & DD_PRIMARY_DEVICE) != 0) return dd.DeviceName;
                    if (firstAttached == null) firstAttached = dd.DeviceName;
                }
                dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            }
            return firstAttached;
        }

        /// <summary>PCI vendor of the card driving the primary monitor: "10DE" NVIDIA, "1002" AMD (null if unknown).</summary>
        public static string PrimaryVendorId()
        {
            var dd = new DISPLAY_DEVICE();
            dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & DD_ATTACHED_TO_DESKTOP) != 0 && (dd.StateFlags & DD_PRIMARY_DEVICE) != 0)
                {
                    var m = Regex.Match(dd.DeviceID ?? "", "VEN_([0-9A-Fa-f]{4})");
                    return m.Success ? m.Groups[1].Value.ToUpperInvariant() : null;
                }
                dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
            }
            return null;
        }

        public static Mode Current(string dev)
        {
            var dm = NewDevMode();
            if (!EnumDisplaySettings(dev, ENUM_CURRENT_SETTINGS, ref dm)) return null;
            return new Mode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
        }

        public static List<Mode> Modes(string dev)
        {
            var list = new List<Mode>();
            var dm = NewDevMode();
            for (int i = 0; EnumDisplaySettings(dev, i, ref dm); i++)
            {
                if (dm.dmBitsPerPel != 32) continue;
                int w = dm.dmPelsWidth, h = dm.dmPelsHeight, hz = dm.dmDisplayFrequency;
                if (!list.Any(m => m.Same(w, h, hz))) list.Add(new Mode(w, h, hz));
            }
            return list.OrderByDescending(m => m.W).ThenByDescending(m => m.H).ThenByDescending(m => m.Hz).ToList();
        }

        /// <summary>Switch the monitor to w x h @ hz (or only test whether it would work).</summary>
        public static int Apply(string dev, int w, int h, int hz, bool testOnly)
        {
            var cur = NewDevMode();
            if (!EnumDisplaySettings(dev, ENUM_CURRENT_SETTINGS, ref cur)) return ERR_READ;
            if (!Modes(dev).Any(m => m.Same(w, h, hz))) return ERR_NO_SUCH_MODE;
            if (cur.dmPelsWidth == w && cur.dmPelsHeight == h && cur.dmDisplayFrequency == hz) return OK;

            var dm = NewDevMode();
            dm.dmPelsWidth = w;
            dm.dmPelsHeight = h;
            dm.dmDisplayFrequency = hz;
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;

            int r = ChangeDisplaySettingsEx(dev, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            if (r != OK || testOnly) return r;
            return ChangeDisplaySettingsEx(dev, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        }

        public static string ErrorText(int r)
        {
            switch (r)
            {
                case OK: return "สำเร็จ";
                case 1: return "ต้องรีสตาร์ทเครื่องก่อนถึงจะเปลี่ยนได้";
                case -1: return "ไดรเวอร์เปลี่ยนโหมดจอไม่สำเร็จ";
                case -2: return "จอไม่รองรับโหมดนี้";
                case -3: return "บันทึกค่าจอไม่ได้";
                case ERR_NO_SUCH_MODE: return "จอนี้ไม่มีโหมดนี้ (ต้องสร้าง Custom Resolution ใน " + (ColorControl.IsAmd ? "AMD Software" : "NVIDIA Control Panel") + " ก่อน)";
                case ERR_READ: return "อ่านค่าจอปัจจุบันไม่ได้";
                default: return "ผิดพลาด (รหัส " + r + ")";
            }
        }
    }

    // =====================================================================
    //  NVIDIA Digital Vibrance through NVAPI (same API the NVIDIA Control Panel uses)
    // =====================================================================
    static class NvApi
    {
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr Query64(uint id);

        [DllImport("nvapi.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr Query32(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int EnumDisplayFn(uint index, out IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DisplayNameFn(IntPtr handle, [Out] byte[] name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetDvcFn(IntPtr handle, uint outputId, ref DvcInfo info);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetDvcFn(IntPtr handle, uint outputId, int level);

        [StructLayout(LayoutKind.Sequential)]
        struct DvcInfo
        {
            public uint version;
            public int current;
            public int min;
            public int max;
        }

        static bool tried, ready;
        static EnumDisplayFn enumDisplay;
        static DisplayNameFn displayName;
        static GetDvcFn getDvc;
        static SetDvcFn setDvc;
        public static string Error = "";

        static T Fn<T>(uint id) where T : class
        {
            IntPtr p = Environment.Is64BitProcess ? Query64(id) : Query32(id);
            if (p == IntPtr.Zero) return null;
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        public static bool Init()
        {
            if (tried) return ready;
            tried = true;
            try
            {
                var init = Fn<InitFn>(0x0150E828);
                enumDisplay = Fn<EnumDisplayFn>(0x9ABDD40D);
                displayName = Fn<DisplayNameFn>(0x22A78B05);
                getDvc = Fn<GetDvcFn>(0x4085DE45);
                setDvc = Fn<SetDvcFn>(0x172409B4);
                if (init == null || enumDisplay == null || getDvc == null || setDvc == null)
                {
                    Error = "ไดรเวอร์ NVIDIA ไม่มีฟังก์ชัน Digital Vibrance";
                    return false;
                }
                int s = init();
                if (s != 0) { Error = "เริ่มต้น NVIDIA API ไม่ได้ (รหัส " + s + ")"; return false; }
                ready = true;
            }
            catch (DllNotFoundException) { Error = "ไม่พบไดรเวอร์การ์ดจอ NVIDIA"; }
            catch (Exception ex) { Error = "NVIDIA API: " + ex.Message; }
            return ready;
        }

        static string NameOf(IntPtr h)
        {
            if (displayName == null) return null;
            var buf = new byte[64];
            if (displayName(h, buf) != 0) return null;
            int n = Array.IndexOf(buf, (byte)0);
            return Encoding.ASCII.GetString(buf, 0, n < 0 ? buf.Length : n);
        }

        /// <summary>NVIDIA display handles for the given Windows display (all of them if none match).</summary>
        static List<IntPtr> Handles(string dev)
        {
            var all = new List<IntPtr>();
            var match = new List<IntPtr>();
            for (uint i = 0; i < 32; i++)
            {
                IntPtr h;
                if (enumDisplay(i, out h) != 0) break;
                all.Add(h);
                string name = NameOf(h);
                if (dev != null && name != null && string.Equals(name, dev, StringComparison.OrdinalIgnoreCase))
                    match.Add(h);
            }
            return match.Count > 0 ? match : all;
        }

        static bool Info(IntPtr h, out DvcInfo info)
        {
            info = new DvcInfo();
            info.version = (uint)(Marshal.SizeOf(typeof(DvcInfo)) | (1 << 16));
            return getDvc(h, 0, ref info) == 0;
        }

        // NVIDIA Control Panel shows 50% (driver level 0) .. 100% (driver level max, usually 63).
        public static int ToLevel(int percent, int max)
        {
            percent = Math.Max(50, Math.Min(100, percent));
            return (int)Math.Round((percent - 50) * max / 50.0);
        }

        public static int ToPercent(int level, int max)
        {
            if (max <= 0) max = 63;
            return 50 + (int)Math.Round(level * 50.0 / max);
        }

        public static bool GetVibrance(string dev, out int percent)
        {
            percent = -1;
            if (!Init()) return false;
            try
            {
                foreach (var h in Handles(dev))
                {
                    DvcInfo info;
                    if (Info(h, out info)) { percent = ToPercent(info.current, info.max); return true; }
                }
                Error = "อ่านค่า Digital Vibrance ไม่ได้ (ไม่พบจอที่ต่อกับการ์ด NVIDIA)";
            }
            catch (Exception ex) { Error = "NVIDIA API: " + ex.Message; }
            return false;
        }

        public static bool SetVibrance(string dev, int percent)
        {
            if (!Init()) return false;
            bool any = false;
            try
            {
                foreach (var h in Handles(dev))
                {
                    DvcInfo info;
                    int max = (Info(h, out info) && info.max > 0) ? info.max : 63;
                    if (setDvc(h, 0, ToLevel(percent, max)) == 0) any = true;
                }
                if (!any) Error = "ตั้งค่า Digital Vibrance ไม่สำเร็จ";
            }
            catch (Exception ex) { Error = "NVIDIA API: " + ex.Message; }
            return any;
        }

        public static string Describe()
        {
            if (!Init()) return "NVAPI: " + Error;
            var sb = new StringBuilder();
            for (uint i = 0; i < 32; i++)
            {
                IntPtr h;
                if (enumDisplay(i, out h) != 0) break;
                DvcInfo info;
                bool ok = Info(h, out info);
                sb.AppendLine("  nv display " + i + ": " + NameOf(h) + "  dvc=" +
                    (ok ? ("cur " + info.current + " min " + info.min + " max " + info.max) : "n/a"));
            }
            return sb.ToString();
        }
    }

    // =====================================================================
    //  AMD Saturation through ADL (AMD Display Library, the API AMD Software uses)
    // =====================================================================
    static class Adl
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string procName);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr MallocFn(int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int CreateFn(MallocFn callback, int enumConnectedAdapters, out IntPtr context);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int AdapterCountFn(IntPtr context, out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int AdapterInfoFn(IntPtr context, IntPtr info, int inputSize);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DisplayInfoFn(IntPtr context, int adapterIndex, out int count, out IntPtr info, int forceDetect);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ColorGetFn(IntPtr context, int adapterIndex, int displayIndex, int colorType, out int current, out int def, out int min, out int max, out int step);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ColorSetFn(IntPtr context, int adapterIndex, int displayIndex, int colorType, int value);

        const int COLOR_SATURATION = 4;                       // ADL_DISPLAY_COLOR_SATURATION
        const int ADAPTER_INFO_SIZE = 1572;                   // sizeof(AdapterInfo) on Windows
        const int DISPLAY_INFO_SIZE = 552;                    // sizeof(ADLDisplayInfo)
        const int OFS_ADAPTER_INDEX = 4, OFS_ADAPTER_DISPLAY_NAME = 536;
        const int OFS_DISPLAY_LOGICAL = 0, OFS_DISPLAY_LOGICAL_ADAPTER = 8, OFS_DISPLAY_INFO_VALUE = 548;
        const int DISPLAY_CONNECTED_AND_MAPPED = 0x1 | 0x2;

        // ADL allocates display lists through this callback; the delegate must stay alive.
        static readonly MallocFn malloc = size => Marshal.AllocHGlobal(size);

        static bool tried, ready;
        static IntPtr context;
        static AdapterCountFn adapterCount;
        static AdapterInfoFn adapterInfo;
        static DisplayInfoFn displayInfo;
        static ColorGetFn colorGet;
        static ColorSetFn colorSet;
        public static string Error = "";

        static T Fn<T>(IntPtr lib, string name) where T : class
        {
            IntPtr p = GetProcAddress(lib, name);
            return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        public static bool Init()
        {
            if (tried) return ready;
            tried = true;
            try
            {
                IntPtr lib = LoadLibrary("atiadlxx.dll");
                if (lib == IntPtr.Zero && !Environment.Is64BitProcess) lib = LoadLibrary("atiadlxy.dll");
                if (lib == IntPtr.Zero) { Error = "ไม่พบไดรเวอร์การ์ดจอ AMD"; return false; }

                var create = Fn<CreateFn>(lib, "ADL2_Main_Control_Create");
                adapterCount = Fn<AdapterCountFn>(lib, "ADL2_Adapter_NumberOfAdapters_Get");
                adapterInfo = Fn<AdapterInfoFn>(lib, "ADL2_Adapter_AdapterInfo_Get");
                displayInfo = Fn<DisplayInfoFn>(lib, "ADL2_Display_DisplayInfo_Get");
                colorGet = Fn<ColorGetFn>(lib, "ADL2_Display_Color_Get");
                colorSet = Fn<ColorSetFn>(lib, "ADL2_Display_Color_Set");
                if (create == null || adapterCount == null || adapterInfo == null || displayInfo == null || colorGet == null || colorSet == null)
                {
                    Error = "ไดรเวอร์ AMD ไม่มีฟังก์ชันปรับ Saturation (ลองอัปเดตไดรเวอร์)";
                    return false;
                }
                int r = create(malloc, 1, out context);
                if (r < 0 || context == IntPtr.Zero) { Error = "เริ่มต้น AMD API ไม่ได้ (รหัส " + r + ")"; return false; }
                ready = true;
            }
            catch (Exception ex) { Error = "AMD API: " + ex.Message; }
            return ready;
        }

        struct Target
        {
            public int Adapter, Display;
            public string WindowsName;
        }

        /// <summary>AMD displays driving the given Windows display (all active ones if none match).</summary>
        static List<Target> Targets(string dev)
        {
            var all = new List<Target>();
            var match = new List<Target>();
            int n;
            if (adapterCount(context, out n) < 0 || n <= 0) return all;

            int size = ADAPTER_INFO_SIZE * n;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.Copy(new byte[size], 0, buf, size);
                if (adapterInfo(context, buf, size) < 0) return all;
                var done = new HashSet<int>();
                for (int i = 0; i < n; i++)
                {
                    IntPtr a = buf + i * ADAPTER_INFO_SIZE;
                    int index = Marshal.ReadInt32(a, OFS_ADAPTER_INDEX);
                    string winName = Marshal.PtrToStringAnsi(a + OFS_ADAPTER_DISPLAY_NAME) ?? "";
                    if (!done.Add(index)) continue;

                    int count;
                    IntPtr list;
                    if (displayInfo(context, index, out count, out list, 0) < 0 || list == IntPtr.Zero) continue;
                    try
                    {
                        for (int k = 0; k < count; k++)
                        {
                            IntPtr d = list + k * DISPLAY_INFO_SIZE;
                            int flags = Marshal.ReadInt32(d, OFS_DISPLAY_INFO_VALUE);
                            if ((flags & DISPLAY_CONNECTED_AND_MAPPED) != DISPLAY_CONNECTED_AND_MAPPED) continue;
                            if (Marshal.ReadInt32(d, OFS_DISPLAY_LOGICAL_ADAPTER) != index) continue;
                            var t = new Target { Adapter = index, Display = Marshal.ReadInt32(d, OFS_DISPLAY_LOGICAL), WindowsName = winName };
                            all.Add(t);
                            if (dev != null && string.Equals(winName, dev, StringComparison.OrdinalIgnoreCase)) match.Add(t);
                        }
                    }
                    finally { Marshal.FreeHGlobal(list); }
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
            return match.Count > 0 ? match : all;
        }

        // The app uses AMD Software's Saturation scale: 0..200, 100 = default.
        // The driver reports its own min/default/max, so map through those.
        static int ToDriver(int ui, int min, int def, int max)
        {
            ui = Math.Max(0, Math.Min(200, ui));
            if (ui >= 100) return def + (int)Math.Round((ui - 100) / 100.0 * (max - def));
            return def - (int)Math.Round((100 - ui) / 100.0 * (def - min));
        }

        static int FromDriver(int v, int min, int def, int max)
        {
            if (v >= def) return max > def ? 100 + (int)Math.Round((v - def) * 100.0 / (max - def)) : 100;
            return def > min ? 100 - (int)Math.Round((def - v) * 100.0 / (def - min)) : 100;
        }

        public static bool GetSaturation(string dev, out int value)
        {
            value = -1;
            if (!Init()) return false;
            try
            {
                foreach (var t in Targets(dev))
                {
                    int cur, def, min, max, step;
                    if (colorGet(context, t.Adapter, t.Display, COLOR_SATURATION, out cur, out def, out min, out max, out step) >= 0)
                    {
                        value = FromDriver(cur, min, def, max);
                        return true;
                    }
                }
                Error = "อ่านค่า Saturation ไม่ได้ (ไม่พบจอที่ต่อกับการ์ด AMD)";
            }
            catch (Exception ex) { Error = "AMD API: " + ex.Message; }
            return false;
        }

        public static bool SetSaturation(string dev, int value)
        {
            if (!Init()) return false;
            bool any = false;
            try
            {
                foreach (var t in Targets(dev))
                {
                    int cur, def, min, max, step;
                    if (colorGet(context, t.Adapter, t.Display, COLOR_SATURATION, out cur, out def, out min, out max, out step) < 0)
                    {
                        min = 0; def = 100; max = 200;
                    }
                    if (colorSet(context, t.Adapter, t.Display, COLOR_SATURATION, ToDriver(value, min, def, max)) >= 0) any = true;
                }
                if (!any) Error = "ตั้งค่า Saturation ไม่สำเร็จ";
            }
            catch (Exception ex) { Error = "AMD API: " + ex.Message; }
            return any;
        }

        public static string Describe()
        {
            if (!Init()) return "ADL: " + Error;
            var sb = new StringBuilder();
            foreach (var t in Targets(null))
            {
                int cur, def, min, max, step;
                int r = colorGet(context, t.Adapter, t.Display, COLOR_SATURATION, out cur, out def, out min, out max, out step);
                sb.AppendLine("  amd adapter " + t.Adapter + " display " + t.Display + ": " + t.WindowsName + "  saturation=" +
                              (r >= 0 ? ("cur " + cur + " def " + def + " min " + min + " max " + max + " step " + step) : "n/a (" + r + ")"));
            }
            return sb.ToString();
        }
    }

    // =====================================================================
    //  Colour boost for whichever card drives the primary monitor:
    //  NVIDIA Digital Vibrance (50..100%) or AMD Saturation (0..200, 100 = default).
    // =====================================================================
    enum GpuVendor { Unknown, Nvidia, Amd }

    static class ColorControl
    {
        static bool detected;
        static GpuVendor vendor;
        public static string Error = "";

        public static GpuVendor Vendor
        {
            get
            {
                if (!detected) { detected = true; vendor = Detect(); }
                return vendor;
            }
            set { detected = true; vendor = value; }   // for --snapshot previews only
        }

        static GpuVendor Detect()
        {
            string ven = Display.PrimaryVendorId();
            if (ven == "10DE") return GpuVendor.Nvidia;
            if (ven == "1002") return GpuVendor.Amd;
            string dev = Display.PrimaryDevice();
            int v;
            if (NvApi.GetVibrance(dev, out v)) return GpuVendor.Nvidia;
            if (Adl.GetSaturation(dev, out v)) return GpuVendor.Amd;
            return GpuVendor.Unknown;
        }

        public static bool IsAmd { get { return Vendor == GpuVendor.Amd; } }
        public static string Title { get { return IsAmd ? "Saturation" : "Digital Vibrance"; } }
        public static int Min { get { return IsAmd ? 0 : 50; } }
        public static int Max { get { return IsAmd ? 200 : 100; } }
        public static int Default { get { return IsAmd ? 100 : 50; } }
        public static int TickStep { get { return IsAmd ? 20 : 10; } }

        public static int ValueOf(Preset p) { return IsAmd ? p.Saturation : p.Vibrance; }

        public static void SetValue(Preset p, int value)
        {
            if (IsAmd) p.Saturation = value;
            else p.Vibrance = value;
        }

        public static string Format(int value) { return IsAmd ? value.ToString() : value + "%"; }
        public static string Format(Preset p) { return Format(ValueOf(p)); }

        /// <summary>Is the screen already at this profile's colour? (AMD allows 1 step of rounding.)</summary>
        public static bool Matches(int now, Preset p)
        {
            return Math.Abs(now - ValueOf(p)) <= (IsAmd ? 1 : 0);
        }

        public static string Hint
        {
            get
            {
                switch (Vendor)
                {
                    case GpuVendor.Amd: return "100 คือค่าเริ่มต้นของ AMD, 200 คือสดสุด (สเกลเดียวกับ AMD Software)";
                    case GpuVendor.Nvidia: return "50% คือค่าเริ่มต้นของ NVIDIA, 100% คือสดสุด (สเกลเดียวกับ NVIDIA Control Panel)";
                    default: return "ไม่พบการ์ดจอ NVIDIA หรือ AMD ที่ต่อกับจอหลัก จะเปลี่ยนได้แค่ขนาดจอ";
                }
            }
        }

        /// <summary>Same "how far from default towards max" on the other card's scale.</summary>
        public static int SaturationFromVibrance(int vibrance) { return Config.Clamp(100 + (vibrance - 50) * 2, 0, 200); }

        public static bool Get(string dev, out int value)
        {
            value = -1;
            bool ok;
            switch (Vendor)
            {
                case GpuVendor.Nvidia: ok = NvApi.GetVibrance(dev, out value); Error = NvApi.Error; break;
                case GpuVendor.Amd: ok = Adl.GetSaturation(dev, out value); Error = Adl.Error; break;
                default: ok = false; Error = "ปรับสีได้เฉพาะการ์ดจอ NVIDIA และ AMD"; break;
            }
            return ok;
        }

        public static bool Apply(string dev, Preset p)
        {
            bool ok;
            switch (Vendor)
            {
                case GpuVendor.Nvidia: ok = NvApi.SetVibrance(dev, p.Vibrance); Error = NvApi.Error; break;
                case GpuVendor.Amd: ok = Adl.SetSaturation(dev, p.Saturation); Error = Adl.Error; break;
                default: ok = true; Error = ""; break;   // other cards: resolution only, nothing to do here
            }
            return ok;
        }
    }

    // =====================================================================
    //  Presets and settings file
    // =====================================================================
    class Preset
    {
        public string Name = "";
        public int Width = 1920, Height = 1080, Hz = 60;
        public int Vibrance = 50;      // NVIDIA Digital Vibrance, 50..100 %
        public int Saturation = 100;   // AMD Saturation, 0..200 (100 = default)
        public string ProcessName = "", LaunchPath = "", LaunchArgs = "";
        public string IconPath = "";   // empty = find the game's own icon automatically
        public bool IsNormal;

        public Preset Clone() { return (Preset)MemberwiseClone(); }

        public string Summary()
        {
            return Width + " × " + Height + "  ·  " + Hz + " Hz  ·  สี " + ColorControl.Format(this);
        }

        public bool CanLaunch { get { return !string.IsNullOrWhiteSpace(LaunchPath); } }

        public string[] ProcessNames()
        {
            return (ProcessName ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Select(s => s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4) : s)
                .Where(s => s.Length > 0)
                .ToArray();
        }
    }

    class Config
    {
        public Preset Normal;
        public List<Preset> Games = new List<Preset>();
        public bool AutoRestore = true, LaunchGame = true, CloseToTray = true;

        static string path;

        public static string FilePath
        {
            get
            {
                if (path != null) return path;
                string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                string local = Path.Combine(exeDir, "settings.ini");
                string roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                              "GameDisplaySwitcher", "settings.ini");
                if (File.Exists(local)) path = local;
                else if (File.Exists(roaming)) path = roaming;
                else path = CanWrite(exeDir) ? local : roaming;
                return path;
            }
        }

        static bool CanWrite(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        public static Config LoadOrCreate()
        {
            if (File.Exists(FilePath))
            {
                try { return Parse(File.ReadAllLines(FilePath, Encoding.UTF8)); }
                catch
                {
                    try { File.Copy(FilePath, FilePath + ".broken", true); } catch { }
                }
            }
            var c = Defaults();
            try { c.Save(); } catch { }
            return c;
        }

        /// <summary>
        /// First-run settings. "Normal" = the current screen settings if the screen is at its full
        /// resolution; if it is currently on a smaller (game) resolution, use full resolution at the
        /// highest refresh rate with the card's default colour instead. Games: see below.
        /// An existing settings.ini is never changed by this.
        /// </summary>
        public static Config Defaults()
        {
            var c = new Config();
            string dev = Display.PrimaryDevice();
            Mode cur = Display.Current(dev) ?? new Mode(1920, 1080, 60);
            Mode native = Display.Modes(dev)
                .OrderByDescending(m => (long)m.W * m.H).ThenByDescending(m => m.Hz)
                .FirstOrDefault() ?? cur;
            bool atNative = cur.W == native.W && cur.H == native.H;
            c.Normal = atNative
                ? new Preset { Name = "ค่าปกติ", IsNormal = true, Width = cur.W, Height = cur.H, Hz = cur.Hz }
                : new Preset { Name = "ค่าปกติ", IsNormal = true, Width = native.W, Height = native.H, Hz = native.Hz };
            int colour;
            if (atNative && ColorControl.Get(dev, out colour))
                ColorControl.SetValue(c.Normal, Clamp(colour, ColorControl.Min, ColorControl.Max));

            // Competitive shooters. Every game starts at 1920 x 1080, 60 Hz: a mode nearly every
            // monitor has, so a fresh download works on any PC; players set their own in the editor.
            // Launch links only where the game lives in one store, so it never opens the wrong launcher.
            c.Games.Add(Game("VALORANT", 90, "VALORANT-Win64-Shipping", FindRiotClient(), "--launch-product=valorant --launch-patchline=live"));
            c.Games.Add(Game("Counter-Strike 2", 50, "cs2", "steam://rungameid/730"));
            c.Games.Add(Game("Apex Legends", 50, "r5apex, r5apex_dx12", "steam://rungameid/1172470"));
            c.Games.Add(Game("PUBG", 70, "TslGame", "steam://rungameid/578080"));
            c.Games.Add(Game("Overwatch 2", 50, "Overwatch", ""));
            c.Games.Add(Game("Rainbow Six Siege", 50, "RainbowSix, RainbowSix_Vulkan, RainbowSix_BE", ""));
            c.Games.Add(Game("Fortnite", 50, "FortniteClient-Win64-Shipping", "com.epicgames.launcher://apps/Fortnite?action=launch&silent=true"));
            c.Games.Add(Game("Call of Duty", 50, "cod", ""));
            c.Games.Add(Game("THE FINALS", 50, "Discovery", "steam://rungameid/2073850"));
            c.Games.Add(Game("Marvel Rivals", 50, "Marvel-Win64-Shipping", "steam://rungameid/2767030"));
            return c;
        }

        static Preset Game(string name, int vibrance, string process, string launch, string args = "")
        {
            return new Preset
            {
                Name = name, Width = 1920, Height = 1080, Hz = 60,
                Vibrance = vibrance, Saturation = ColorControl.SaturationFromVibrance(vibrance),
                ProcessName = process, LaunchPath = launch ?? "", LaunchArgs = args
            };
        }

        static string FindRiotClient()
        {
            string[] keys =
            {
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Riot Game valorant.live",
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Riot Game Riot_Client."
            };
            foreach (var k in keys)
            {
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(k))
                    {
                        if (key == null) continue;
                        string s = key.GetValue("UninstallString") as string ?? "";
                        var m = Regex.Match(s, "\"([^\"]*RiotClientServices\\.exe)\"", RegexOptions.IgnoreCase);
                        if (m.Success && File.Exists(m.Groups[1].Value)) return m.Groups[1].Value;
                    }
                }
                catch { }
            }
            string def = @"C:\Riot Games\Riot Client\RiotClientServices.exe";
            return File.Exists(def) ? def : "";
        }

        public static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        static Config Parse(string[] lines)
        {
            var sections = new List<KeyValuePair<string, Dictionary<string, string>>>();
            Dictionary<string, string> cur = null;
            foreach (var raw in lines)
            {
                string t = raw.Trim();
                if (t.Length == 0 || t.StartsWith(";") || t.StartsWith("#")) continue;
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    cur = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    sections.Add(new KeyValuePair<string, Dictionary<string, string>>(t.Substring(1, t.Length - 2).Trim(), cur));
                    continue;
                }
                int eq = t.IndexOf('=');
                if (cur != null && eq > 0) cur[t.Substring(0, eq).Trim()] = t.Substring(eq + 1).Trim();
            }

            var c = new Config();
            foreach (var s in sections)
            {
                if (s.Key.Equals("Settings", StringComparison.OrdinalIgnoreCase))
                {
                    c.AutoRestore = GetInt(s.Value, "AutoRestore", 1) != 0;
                    c.LaunchGame = GetInt(s.Value, "LaunchGame", 1) != 0;
                    c.CloseToTray = GetInt(s.Value, "CloseToTray", 1) != 0;
                }
                else if (s.Key.Equals("Normal", StringComparison.OrdinalIgnoreCase)) c.Normal = FromSection(s.Value, true);
                else if (s.Key.StartsWith("Game", StringComparison.OrdinalIgnoreCase)) c.Games.Add(FromSection(s.Value, false));
            }
            if (c.Normal == null) c.Normal = Defaults().Normal;
            return c;
        }

        static string Get(Dictionary<string, string> d, string k, string def)
        {
            string v;
            return d.TryGetValue(k, out v) ? v : def;
        }

        static int GetInt(Dictionary<string, string> d, string k, int def)
        {
            int v;
            return int.TryParse(Get(d, k, ""), out v) ? v : def;
        }

        static Preset FromSection(Dictionary<string, string> d, bool normal)
        {
            var p = new Preset();
            p.IsNormal = normal;
            p.Name = normal ? "ค่าปกติ" : Get(d, "Name", "เกม");
            p.Width = GetInt(d, "Width", 1920);
            p.Height = GetInt(d, "Height", 1080);
            p.Hz = GetInt(d, "Hz", 60);
            p.Vibrance = Clamp(GetInt(d, "Vibrance", 50), 50, 100);
            p.Saturation = Clamp(GetInt(d, "Saturation", ColorControl.SaturationFromVibrance(p.Vibrance)), 0, 200);
            p.ProcessName = Get(d, "Process", "");
            p.LaunchPath = Get(d, "LaunchPath", "");
            p.LaunchArgs = Get(d, "LaunchArgs", "");
            p.IconPath = Get(d, "Icon", "");
            return p;
        }

        static void WriteSection(StringBuilder sb, string section, Preset p)
        {
            sb.AppendLine("[" + section + "]");
            if (!p.IsNormal) sb.AppendLine("Name=" + p.Name);
            sb.AppendLine("Width=" + p.Width);
            sb.AppendLine("Height=" + p.Height);
            sb.AppendLine("Hz=" + p.Hz);
            sb.AppendLine("Vibrance=" + p.Vibrance);
            sb.AppendLine("Saturation=" + p.Saturation);
            if (!p.IsNormal)
            {
                sb.AppendLine("Process=" + p.ProcessName);
                sb.AppendLine("LaunchPath=" + p.LaunchPath);
                sb.AppendLine("LaunchArgs=" + p.LaunchArgs);
                sb.AppendLine("Icon=" + p.IconPath);
            }
            sb.AppendLine();
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; Competitive Display by Chomero - settings (edit in the app: \"แก้ไขโปรไฟล์\")");
            sb.AppendLine("; Vibrance   = NVIDIA Digital Vibrance like NVIDIA Control Panel (50 = NVIDIA default, 100 = max)");
            sb.AppendLine("; Saturation = AMD Saturation like AMD Software (100 = AMD default, 200 = max)");
            sb.AppendLine("; Process  = game process name; when it closes the app switches back to [Normal]");
            sb.AppendLine();
            sb.AppendLine("[Settings]");
            sb.AppendLine("AutoRestore=" + (AutoRestore ? 1 : 0));
            sb.AppendLine("LaunchGame=" + (LaunchGame ? 1 : 0));
            sb.AppendLine("CloseToTray=" + (CloseToTray ? 1 : 0));
            sb.AppendLine();
            WriteSection(sb, "Normal", Normal);
            for (int i = 0; i < Games.Count; i++) WriteSection(sb, "Game" + (i + 1), Games[i]);
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true));
        }
    }

    // =====================================================================
    //  Start with Windows (per-user Run key, no admin needed)
    // =====================================================================
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "CompetitiveDisplay";
        const string OldValueName = "GameDisplaySwitcher";   // before 1.3.0 (Game Display Switcher)

        static string Command { get { return "\"" + Application.ExecutablePath + "\" --tray"; } }

        /// <summary>
        /// The program used to be GameDisplaySwitcher.exe. If that one was set to start with Windows,
        /// point the setting at this exe instead so the user does not have to tick it again.
        /// </summary>
        public static void MigrateOldName()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null || k.GetValue(OldValueName) == null) return;
                    k.DeleteValue(OldValueName, false);
                    if (k.GetValue(ValueName) == null) k.SetValue(ValueName, Command);
                }
            }
            catch { }
        }

        /// <summary>True when Windows will start this copy of the program at sign-in.</summary>
        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var v = k == null ? null : k.GetValue(ValueName) as string;
                    return v != null && v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static void Set(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(ValueName, Command);
                else k.DeleteValue(ValueName, false);
            }
        }
    }

    // =====================================================================
    //  Game detection: reads the Windows process list by name only.
    //  It never opens the game process (no handle, no memory access), so it is
    //  the same kind of check Task Manager or Discord's game detection does.
    // =====================================================================
    static class GameProcesses
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        const uint TH32CS_SNAPPROCESS = 0x2;

        public static HashSet<string> RunningNames()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return names;
            try
            {
                var e = new PROCESSENTRY32();
                e.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (Process32First(snap, ref e))
                {
                    do
                    {
                        string n = e.szExeFile ?? "";
                        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                        names.Add(n);
                    } while (Process32Next(snap, ref e));
                }
            }
            finally { CloseHandle(snap); }
            return names;
        }

        public static bool IsRunning(Preset p)
        {
            var wanted = p.ProcessNames();
            if (wanted.Length == 0) return false;
            var running = RunningNames();
            return wanted.Any(running.Contains);
        }
    }
}
