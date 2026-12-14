using System;

namespace WinSnap
{
    /// <summary>The calling thread's last failure: HRESULT, the step that failed, and detail.</summary>
    internal static class Errors
    {
        [ThreadStatic] private static int _hresult;
        [ThreadStatic] private static string _text;

        /// <summary>Records a failure and returns <paramref name="code"/> (a Snap result code).</summary>
        internal static int Fail(int code, string step, int hresult, string detail)
        {
            _hresult = hresult;
            _text = Format(step, hresult, detail);
            return code;
        }

        /// <summary>"step: 0xHHHHHHHH: detail" - the first two parts name the kind of failure.</summary>
        internal static string Format(string step, int hresult, string detail) => step + ": 0x" + hresult.ToString("X8") + ": " + detail;

        internal static int Last(out string text)
        {
            text = _text ?? "";
            return _hresult;
        }

        /// <summary>Called at each public entry: the last error then always belongs to the last call.</summary>
        internal static void Clear()
        {
            _hresult = 0;
            _text = null;
        }

        /// <summary>Copies text into a UTF-16 buffer of len units, NUL-terminated and cut to fit. Returns the units it needs, NUL included.</summary>
        internal static unsafe uint CopyWide(string text, char* buf, uint len)
        {
            if (buf != null && len > 0)
            {
                int n = Math.Min(text.Length, (int)len - 1);
                for (int i = 0; i < n; i++) buf[i] = text[i];
                buf[n] = '\0';
            }
            return (uint)text.Length + 1;
        }
    }
}
