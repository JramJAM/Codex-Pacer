// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Pacer
{
    internal static class CodexReader
    {
        private static string FindCli()
        {
#if LINUX
            foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':'))
            {
                if (!directory.StartsWith("/", StringComparison.Ordinal)) continue;
                string cli = Path.Combine(directory, "codex");
                if (File.Exists(cli) && access(cli, 1) == 0) return cli;
            }
            throw new ReadFailure("Install the Linux Codex CLI on PATH and sign in, then refresh.");
#else
            // The Store app bundles the CLI but may not expose a codex.exe alias.
            const string packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
            using (var repository = Registry.CurrentUser.OpenSubKey(packages))
            {
                if (repository != null)
                {
                    foreach (string name in repository.GetSubKeyNames())
                    {
                        if (!name.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) ||
                            !name.EndsWith("__2p2nqsd0c76g0", StringComparison.OrdinalIgnoreCase)) continue;
                        using (var package = repository.OpenSubKey(name))
                        {
                            var root = package == null ? null : package.GetValue("PackageRootFolder") as string;
                            if (root == null) continue;
                            string cli = Path.Combine(root, @"app\resources\codex.exe");
                            if (File.Exists(cli)) return cli;
                        }
                    }
                }
            }

            // Only explicitly configured absolute directories. Never search the working directory.
            foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                string dir = entry.Trim().Trim('"');
                if (dir.Length < 3 || dir[1] != ':' || dir[2] != '\\' || dir.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                    continue;
                string cli = Path.Combine(dir, "codex.exe");
                if (File.Exists(cli)) return cli;
            }
            throw new ReadFailure("Install Codex for Windows or add codex.exe to PATH.");
#endif
        }

#if LINUX
        [System.Runtime.InteropServices.DllImport("libc")]
        static extern int access(string path, int mode);
#endif

        public static Reading Read(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var process = new Process())
            {
                try
                {
                    process.StartInfo = new ProcessStartInfo(FindCli(), "app-server")
                    {
#if LINUX
                        WorkingDirectory = "/",
#else
                        WorkingDirectory = Environment.SystemDirectory,
#endif
                        UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardInput = true, RedirectStandardOutput = true,
                        RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
                    };
                    process.Start();
                    timeout.CancelAfter(TimeSpan.FromSeconds(20));
                    using (timeout.Token.Register(() => Stop(process)))
                    {
                        try
                        {
                            // Drain diagnostics without logging or displaying private server output.
                            process.BeginErrorReadLine();
                            var input = process.StandardInput;
                            input.WriteLine(@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""jam_codex_pacer"",""version"":""1.0.0""}}}");
                            Receive(process.StandardOutput, 1);
                            input.WriteLine(@"{""method"":""initialized"",""params"":{}}");
                            input.WriteLine(@"{""id"":2,""method"":""account/rateLimits/read""}");
                            var result = Receive(process.StandardOutput, 2);
                            return Weekly(result, DateTimeOffset.UtcNow);
                        }
                        finally
                        {
                            try
                            {
                                process.StandardInput.Close();
                                if (!process.WaitForExit(1000)) Stop(process);
                            }
                            catch (IOException) { Stop(process); }
                        }
                    }
                }
                catch (Exception error)
                {
                    token.ThrowIfCancellationRequested();
                    if (timeout.IsCancellationRequested) throw new ReadFailure("Codex timed out. Check your connection and refresh.");
                    if (error is ReadFailure) throw;
                    throw new ReadFailure("Could not read Codex usage. Check your installation and refresh.");
                }
            }
        }

        private static void Stop(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        private static object Field(Json obj, string key)
        {
            object value;
            return obj != null && obj.TryGetValue(key, out value) ? value : null;
        }

        internal static Json Receive(TextReader output, int id)
        {
            var serializer = new JavaScriptSerializer();
            string line;
            while ((line = output.ReadLine()) != null)
            {
                var reply = serializer.DeserializeObject(line) as Json;
                if (reply == null || reply.ContainsKey("method") || !Equals(Field(reply, "id"), id)) continue;
                var result = Field(reply, "result") as Json;
                if (result == null || reply.ContainsKey("error"))
                    throw new ReadFailure("Check your ChatGPT sign-in in Codex and your internet connection.");
                return result;
            }
            throw new ReadFailure("Codex closed before reporting usage. Try refreshing.");
        }

        internal static Reading Weekly(Json result, DateTimeOffset now)
        {
            var buckets = Field(result, "rateLimitsByLimitId") as Json;
            var codex = Field(buckets, "codex") as Json;
            var legacy = Field(result, "rateLimits") as Json;
            var reading = Window(codex, now);
            if (reading == null && (codex == null || Equals(Field(legacy, "limitId"), "codex")))
                reading = Window(legacy, now);

            // A model-specific quota must never replace an explicitly identified Codex quota.
            if (codex == null && legacy == null && buckets != null && buckets.Count == 1)
                foreach (var bucket in buckets.Values) reading = Window(bucket as Json, now);
            if (reading == null) throw new ReadFailure("Codex did not report a current weekly limit. Try refreshing later.");
            return reading;
        }

        private static Reading Window(Json bucket, DateTimeOffset now)
        {
            foreach (string key in new[] { "primary", "secondary" })
            {
                var window = Field(bucket, key) as Json;
                if (!Equals(Field(window, "windowDurationMins"), 10080)) continue;
                object usage = Field(window, "usedPercent");
                object reset = Field(window, "resetsAt");
                if (!(usage is int || usage is decimal) || !(reset is int || reset is long)) continue;
                decimal used = Convert.ToDecimal(usage);
                long seconds = Convert.ToInt64(reset);
                if (used < 0 || used > 100 || seconds <= now.ToUnixTimeSeconds() ||
                    seconds > now.AddDays(7).AddMinutes(5).ToUnixTimeSeconds()) continue;
                return new Reading(100 - used, DateTimeOffset.FromUnixTimeSeconds(seconds));
            }
            return null;
        }
    }
}
