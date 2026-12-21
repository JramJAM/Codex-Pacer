// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.IO;
using System.Threading;

namespace Pacer
{
    internal static class ReaderTests
    {
        private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(2200000000);
        private const string Weekly = @"{""windowDurationMins"":10080,""usedPercent"":34,""resetsAt"":2200400000}";
        private const string Short = @"{""windowDurationMins"":300,""usedPercent"":4,""resetsAt"":2200001000}";

        private static Reading Read(string fields)
        {
            string lines = "{\"method\":\"status\"}\n{\"id\":1,\"result\":{}}\n" +
                "{\"id\":2,\"result\":{" + fields + "}}";
            return CodexReader.Weekly(CodexReader.Receive(new StringReader(lines), 2), Now);
        }

        private static void Reject(string fields)
        {
            try { Read(fields); }
            catch (ReadFailure) { return; }
            throw new Exception("Expected unavailable weekly reading.");
        }

        public static void Run()
        {
            const string primary = "{\"primary\":" + Weekly + "}";
            const string other = "\"rateLimits\":" + primary;
            const string map = "\"rateLimitsByLimitId\":{\"codex\":";
            var reading = Read(other);
            if (reading.Remaining != 66 || reading.Reset.ToUnixTimeSeconds() != 2200400000)
                throw new Exception("Legacy weekly window or 64-bit reset failed.");

            var secondary = Read(other + "," + map + "{\"primary\":" + Short + ",\"secondary\":" +
                Weekly.Replace("34", "40.5") + "}}");
            if (secondary.Remaining != 59.5m) throw new Exception("Expected preferred weekly Codex bucket.");

            Reject(other + "," + map + "{\"secondary\":" + Short + "}}");
            Reject("\"rateLimits\":null");
            Reject(other.Replace("10080", "300"));
            Reject(other.Replace("34", "101"));
            Reject(other.Replace("34", "-1"));
            Reject(other.Replace("34", "null"));
            Reject(other.Replace("2200400000", "2200000000"));
            Reject(other.Replace("2200400000", "2200400000000"));

            try
            {
                CodexReader.Receive(new StringReader("{\"id\":2,\"error\":{\"message\":\"sensitive\"}}"), 2);
                throw new Exception("Expected server error.");
            }
            catch (ReadFailure error)
            {
                if (error.Message.Contains("sensitive")) throw new Exception("Server message leaked.");
            }

            try { CodexReader.Read(new CancellationToken(true)); }
            catch (OperationCanceledException) { return; }
            throw new Exception("Expected pre-cancelled request.");
        }
    }
}
