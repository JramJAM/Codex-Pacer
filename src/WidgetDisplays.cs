// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Pacer
{
    // Screen.DeviceName identifies the desktop source, not the physical display.
    // Match it to the active target's friendly name when Windows provides one.
    internal static class WidgetDisplays
    {
        const uint ActivePaths = 2;

        // DISPLAYCONFIG_PATH_INFO has a 20-byte source and a 48-byte target
        // followed by flags. Each adapter LUID consists of two 32-bit fields.
        [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 72)]
        struct DisplayPath
        {
            public long SourceAdapter;
            public uint SourceId, ModeIndex, Flags;
            public long TargetAdapter;
            public uint TargetId;
        }

        [StructLayout(LayoutKind.Sequential, Size = 64)]
        struct ModeInfo { }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct Header
        {
            public uint Type, Size;
            public long Adapter;
            public uint Id;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        struct Source
        {
            public Header Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        struct Target
        {
            public Header Header;
            public uint Flags, Technology;
            public ushort Manufacturer, Product;
            public uint Connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DevicePath;
        }

        [DllImport("user32.dll")]
        static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);

        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] DisplayPath[] pathBuffer,
            ref uint modes, [Out] ModeInfo[] modeBuffer, IntPtr topology);

        [DllImport("user32.dll")]
        static extern int DisplayConfigGetDeviceInfo(ref Source source);

        [DllImport("user32.dll")]
        static extern int DisplayConfigGetDeviceInfo(ref Target target);

        internal static string Label(int number, string name)
        {
            string label = "Monitor " + number;
            return string.IsNullOrWhiteSpace(name) ? label : label + " \u2014 " + name.Trim();
        }

        internal static Dictionary<string, string> FriendlyNames()
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Remote sessions may deny this query. Screen enumeration still works.
            for (int attempt = 0; attempt < 2; ++attempt)
            {
                uint count, modes;
                if (GetDisplayConfigBufferSizes(ActivePaths, out count, out modes) != 0 || count == 0) break;
                var paths = new DisplayPath[count];
                int result = QueryDisplayConfig(ActivePaths, ref count, paths, ref modes, new ModeInfo[modes], IntPtr.Zero);
                if (result == 122) continue; // Display topology changed while allocating.
                if (result != 0) break;
                for (int i = 0; i < count; ++i)
                {
                    var path = paths[i];
                    var source = new Source { Header = new Header { Type = 1, Size = (uint)Marshal.SizeOf(typeof(Source)),
                        Adapter = path.SourceAdapter, Id = path.SourceId } };
                    var target = new Target { Header = new Header { Type = 2, Size = (uint)Marshal.SizeOf(typeof(Target)),
                        Adapter = path.TargetAdapter, Id = path.TargetId } };
                    if (DisplayConfigGetDeviceInfo(ref source) == 0 && DisplayConfigGetDeviceInfo(ref target) == 0 &&
                        !string.IsNullOrWhiteSpace(source.Device) && !string.IsNullOrWhiteSpace(target.Name))
                        names[source.Device] = target.Name;
                }
                break;
            }
            return names;
        }
    }
}
