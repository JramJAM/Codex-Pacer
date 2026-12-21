// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace Pacer
{
    internal sealed class WindowsStartup
    {
        internal const string TrayArgument = "--tray";
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly string keyPath;
        readonly string command;

        internal WindowsStartup() : this(Run, Assembly.GetExecutingAssembly().Location) { }

        internal WindowsStartup(string keyPath, string executable)
        {
            this.keyPath = keyPath;
            command = "\"" + executable + "\" " + TrayArgument;
        }

        internal static bool TrayOnly(string[] args)
        {
            return args.Length == 1 && string.Equals(args[0], TrayArgument, StringComparison.OrdinalIgnoreCase);
        }

        bool Matches(RegistryKey key)
        {
            if (key == null) return false;
            var value = key.GetValue(Program.Title, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value == null && !Array.Exists(key.GetValueNames(),
                name => string.Equals(name, Program.Title, StringComparison.OrdinalIgnoreCase))) return false;

            if (key.GetValueKind(Program.Title) != RegistryValueKind.String ||
                !string.Equals(value as string, command, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A different startup entry uses this name. Check Windows Startup apps.");
            return true;
        }

        public bool Enabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(keyPath))
                    return Matches(key);
            }
            set
            {
                if (value && command.Length > 260)
                    throw new InvalidOperationException("Move Pacer to a shorter path to start it with Windows.");
                using (var key = value ? Registry.CurrentUser.CreateSubKey(keyPath) :
                                         Registry.CurrentUser.OpenSubKey(keyPath, true))
                {
                    if (Matches(key) == value) return;
                    if (value) key.SetValue(Program.Title, command, RegistryValueKind.String);
                    else key.DeleteValue(Program.Title);
                    if (Matches(key) != value) throw new IOException();
                }
            }
        }
    }
}
