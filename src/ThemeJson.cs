// SPDX-FileCopyrightText: 2026 JramJAM
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace Pacer
{
    // JavaScriptSerializer accepts non-JSON syntax, overwrites duplicate keys and
    // converts some strings to dates. Theme extensions must survive a round trip.
    internal sealed class ThemeJson
    {
        const int MaxDepth = 64;
        internal const int MaxBytes = 16 * 1024 * 1024;
        readonly string input;
        int position;

        ThemeJson(string json) { input = json; }

        internal static object Parse(string json)
        {
            var reader = new ThemeJson(json ?? "");
            reader.Take('\uFEFF');
            object result = reader.ReadValue(0);
            reader.SkipWhitespace();
            if (reader.position != reader.input.Length) throw reader.Invalid();
            return result;
        }

        InvalidDataException Invalid()
        {
            return new InvalidDataException("Invalid theme JSON at character " + (position + 1) + ".");
        }

        char Current { get { return position < input.Length ? input[position] : '\0'; } }

        bool Take(char c)
        {
            if (Current != c) return false;
            position++;
            return true;
        }

        void SkipWhitespace()
        {
            while (Current == ' ' || Current == '\t' || Current == '\r' || Current == '\n') position++;
        }

        object ReadValue(int depth)
        {
            SkipWhitespace();
            switch (Current)
            {
                case '"': return ReadString();
                case 't': Literal("true"); return true;
                case 'f': Literal("false"); return false;
                case 'n': Literal("null"); return null;
                case '{':
                case '[':
                    if (depth >= MaxDepth) throw Invalid();
                    return input[position++] == '{' ? (object)ReadObject(depth + 1) : ReadArray(depth + 1);
                default: return ReadNumber();
            }
        }

        void Literal(string token)
        {
            foreach (char c in token) if (!Take(c)) throw Invalid();
        }

        Json ReadObject(int depth)
        {
            var result = new Json(StringComparer.Ordinal);
            SkipWhitespace();
            if (Take('}')) return result;
            do
            {
                SkipWhitespace();
                string key = ReadString();
                SkipWhitespace();
                if (!Take(':') || result.ContainsKey(key)) throw Invalid();
                result.Add(key, ReadValue(depth));
                SkipWhitespace();
            } while (Take(','));
            if (!Take('}')) throw Invalid();
            return result;
        }

        object[] ReadArray(int depth)
        {
            var result = new List<object>();
            SkipWhitespace();
            if (Take(']')) return result.ToArray();
            do
            {
                result.Add(ReadValue(depth));
                SkipWhitespace();
            } while (Take(','));
            if (!Take(']')) throw Invalid();
            return result.ToArray();
        }

        string ReadString()
        {
            if (!Take('"')) throw Invalid();
            var text = new StringBuilder();
            while (!Take('"'))
            {
                if (Current < ' ') throw Invalid();
                text.Append(Take('\\') ? Escape() : input[position++]);
            }
            return CheckUnicode(text.ToString());
        }

        char Escape()
        {
            if (position == input.Length) throw Invalid();
            char c = input[position++];
            switch (c)
            {
                case '"': case '/': case '\\': return c;
                case 'b': return '\b';
                case 'f': return '\f';
                case 'n': return '\n';
                case 'r': return '\r';
                case 't': return '\t';
                case 'u':
                    int code = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        int hex = "0123456789ABCDEF".IndexOf(char.ToUpperInvariant(Current));
                        if (hex < 0) throw Invalid();
                        code = code * 16 + hex;
                        position++;
                    }
                    return (char)code;
                default: throw Invalid();
            }
        }

        static string CheckUnicode(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (!char.IsSurrogate(text[i])) continue;
                if (!char.IsSurrogatePair(text, i)) throw new InvalidDataException("Invalid Unicode in theme JSON.");
                i++;
            }
            return text;
        }

        Number ReadNumber()
        {
            int start = position;
            Take('-');
            if (!Take('0')) Digits();
            if (Take('.')) Digits();
            if (Take('e') || Take('E'))
            {
                if (!Take('+')) Take('-');
                Digits();
            }
            return new Number(input.Substring(start, position - start));
        }

        void Digits()
        {
            int start = position;
            while (Current >= '0' && Current <= '9') position++;
            if (start == position) throw Invalid();
        }

        internal sealed class Number
        {
            internal readonly string Raw;
            internal Number(string raw) { Raw = raw; }

            // Decimal point position relative to the first significant digit.
            // Even a very long exponent can be bounded once larger than the input.
            internal string SignificantDigits(out long point)
            {
                int end = Raw.IndexOfAny(new[] { 'e', 'E' });
                long exponent = 0;
                if (end < 0) end = Raw.Length;
                else
                {
                    int i = end + 1;
                    bool negative = Raw[i] == '-';
                    if (negative || Raw[i] == '+') i++;
                    while (i < Raw.Length && exponent <= int.MaxValue)
                        exponent = exponent * 10 + (Raw[i++] - '0');
                    if (negative) exponent = -exponent;
                }
                string mantissa = Raw.Substring(0, end).TrimStart('-');
                int dot = mantissa.IndexOf('.');
                if (dot >= 0) exponent -= mantissa.Length - dot - 1;
                string digits = mantissa.Replace(".", "").TrimStart('0');
                point = exponent + digits.Length;
                return digits.TrimEnd('0');
            }
        }

        internal static bool IsDefaultOpacity(object value)
        {
            var number = value as Number;
            long point;
            return number != null && number.SignificantDigits(out point) == "48" && point == 0;
        }

        internal static bool TryOpacity(object value, out double opacity)
        {
            opacity = 0;
            var number = value as Number;
            if (number == null) return false;
            long point;
            string digits = number.SignificantDigits(out point);
            if (digits.Length == 0) return true; // Includes negative zero.
            if (number.Raw[0] == '-' || point > 1 || (point == 1 && digits != "1")) return false;
            if (point < -324) return true;
            // Round only for display, after the exact range check. Normalize the
            // exponent first so legacy runtimes can parse even very long inputs.
            if (digits.Length > 19) digits = digits.Substring(0, 19);
            return double.TryParse(digits + "e" + (point - digits.Length).ToString(CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out opacity);
        }

        // JSON object order and number formatting do not make an imported
        // default a new personal override. Array order remains significant.
        internal static bool Equivalent(object left, object right)
        {
            if (Equals(left, right)) return true;
            var a = left as Json;
            var b = right as Json;
            if (a != null && b != null)
            {
                if (a.Count != b.Count) return false;
                foreach (var pair in a)
                {
                    object value;
                    if (!b.TryGetValue(pair.Key, out value) || !Equivalent(pair.Value, value)) return false;
                }
                return true;
            }
            var x = left as object[];
            var y = right as object[];
            if (x != null && y != null)
            {
                if (x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++) if (!Equivalent(x[i], y[i])) return false;
                return true;
            }
            var first = left as Number;
            var second = right as Number;
            if (first == null || second == null) return false;
            long p, q;
            string digits = first.SignificantDigits(out p);
            if (digits != second.SignificantDigits(out q)) return false;
            return digits.Length == 0 || (p == q && (first.Raw[0] == '-') == (second.Raw[0] == '-'));
        }

        internal static string Serialize(object value)
        {
            var output = new StringBuilder();
            Write(output, value, 0);
            return output.ToString();
        }

        static void Write(StringBuilder output, object value, int depth)
        {
            // Prevent pretty-printing a deeply nested, compact array from
            // allocating far beyond the file limit before the UTF-8 size check.
            if (output.Length > MaxBytes) throw new InvalidDataException("The collection exceeds 16 MiB.");
            if (value == null) output.Append("null");
            else if (value is string) Quote(output, (string)value);
            else if (value is bool) output.Append((bool)value ? "true" : "false");
            else if (value is Number) output.Append(((Number)value).Raw);
            else
            {
                var fields = value as Json;
                var items = value as object[];
                if (depth >= MaxDepth || (fields == null && items == null))
                    throw new InvalidDataException("Unsupported theme JSON value or nesting depth.");
                output.Append(fields == null ? '[' : '{');
                int count = 0;
                if (fields != null)
                {
                    foreach (var pair in fields)
                    {
                        StartItem(output, count++, depth);
                        Quote(output, pair.Key);
                        output.Append(": ");
                        Write(output, pair.Value, depth + 1);
                    }
                }
                else foreach (var item in items)
                {
                    StartItem(output, count++, depth);
                    Write(output, item, depth + 1);
                }
                if (count > 0) output.Append('\n').Append(' ', depth * 2);
                output.Append(fields == null ? ']' : '}');
            }
        }

        static void StartItem(StringBuilder output, int index, int depth)
        {
            if (index > 0) output.Append(',');
            output.Append('\n').Append(' ', 2 * (depth + 1));
        }

        static void Quote(StringBuilder output, string text)
        {
            output.Append('"');
            foreach (char c in CheckUnicode(text))
            {
                if (c == '"' || c == '\\') output.Append('\\').Append(c);
                else if (c < ' ') output.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                else output.Append(c);
            }
            output.Append('"');
        }
    }
}
