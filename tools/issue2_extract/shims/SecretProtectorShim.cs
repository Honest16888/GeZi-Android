// GeZiMobile 移植垫片：非 Windows 平台无 DPAPI（ProtectedData）。
// 保持 fail-closed 语义：不提供明文回退，Protect 抛 SecretProtectionException，
// LinkSnapshot.Pack 会捕获并返回空串（不落明文快照），Unprotect 返回空串。
using System;

namespace GeZi.Core.Support
{
    public static class SecretProtector
    {
        public sealed class SecretProtectionException : Exception
        {
            public SecretProtectionException(string message, Exception inner)
                : base(message, inner) { }
        }

        private const string Prefix = "enc:v1:";

        public static string EntropyFilePath => string.Empty;

        public static Action<string> DiagSink { get; set; }

        public static bool IsProtected(string value)
            => !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.Ordinal);

        public static string ProtectField(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return plain;
            if (IsProtected(plain)) return plain;
            return Protect(plain);
        }

        public static string UnprotectField(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return stored;
            if (!IsProtected(stored)) return stored;
            return string.Empty;
        }

        public static void ClearFieldCache() { }

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return plain;
            throw new SecretProtectionException(
                "DPAPI is not supported on this platform.",
                new PlatformNotSupportedException());
        }

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return stored;
            if (!IsProtected(stored)) return stored;
            return string.Empty;
        }
    }
}
