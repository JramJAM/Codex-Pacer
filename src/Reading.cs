// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;

namespace Pacer
{
    internal sealed class Reading
    {
        public readonly decimal Remaining;
        public readonly DateTimeOffset Reset;

        public Reading(decimal remaining, DateTimeOffset reset)
        {
            Remaining = remaining;
            Reset = reset;
        }
    }

    internal class ReadFailure : Exception
    {
        public ReadFailure(string message) : base(message) { }
    }
}
