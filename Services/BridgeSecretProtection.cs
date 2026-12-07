using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ArcadeLeagueBridge;

/// <summary>Protects the machine token with Windows DPAPI for the current Windows user.</summary>
internal static class BridgeSecretProtection
{
    private const uint CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Length;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob input,
        string? description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        uint flags,
        out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob input,
        IntPtr description,
        IntPtr optionalEntropy,
        IntPtr reserved,
        IntPtr prompt,
        uint flags,
        out DataBlob output);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static string ProtectToBase64(string plaintext)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Secure credential storage for Linux and macOS is not included in this Windows-first Avalonia preview. Native Secret Service and Keychain support will be added before those editions are released.");
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);
        var inputBytes = Encoding.UTF8.GetBytes(plaintext);
        var input = AllocateBlob(inputBytes);
        DataBlob output = default;
        try
        {
            if (!CryptProtectData(ref input, "Arcade League Bridge device token", IntPtr.Zero,
                    IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not protect the Bridge device token.");
            }
            return Convert.ToBase64String(ReadBlob(output));
        }
        finally
        {
            FreeInputBlob(ref input);
            if (output.Data != IntPtr.Zero) _ = LocalFree(output.Data);
            CryptographicOperations.ZeroMemory(inputBytes);
        }
    }

    public static string UnprotectFromBase64(string protectedBase64)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Secure credential storage for Linux and macOS is not included in this Windows-first Avalonia preview. Native Secret Service and Keychain support will be added before those editions are released.");
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedBase64);
        byte[] protectedBytes;
        try { protectedBytes = Convert.FromBase64String(protectedBase64); }
        catch (FormatException ex) { throw new InvalidDataException("The saved Bridge credential is damaged. Pair this machine again.", ex); }

        var input = AllocateBlob(protectedBytes);
        DataBlob output = default;
        try
        {
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    IntPtr.Zero, CryptProtectUiForbidden, out output))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not unlock the Bridge device token. Sign in to the Windows account that paired this PC, or pair it again.");
            }
            var clear = ReadBlob(output);
            try { return Encoding.UTF8.GetString(clear); }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        finally
        {
            FreeInputBlob(ref input);
            if (output.Data != IntPtr.Zero) _ = LocalFree(output.Data);
            CryptographicOperations.ZeroMemory(protectedBytes);
        }
    }

    private static DataBlob AllocateBlob(byte[] bytes)
    {
        var pointer = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, pointer, bytes.Length);
        return new DataBlob { Length = bytes.Length, Data = pointer };
    }

    private static byte[] ReadBlob(DataBlob blob)
    {
        if (blob.Length < 0 || blob.Length > 1024 * 1024) throw new InvalidDataException("Unexpected protected data size.");
        var result = new byte[blob.Length];
        if (blob.Length > 0) Marshal.Copy(blob.Data, result, 0, blob.Length);
        return result;
    }

    private static void FreeInputBlob(ref DataBlob blob)
    {
        if (blob.Data != IntPtr.Zero)
        {
            // Clear the unmanaged input buffer before releasing it.
            for (var i = 0; i < blob.Length; i++) Marshal.WriteByte(blob.Data, i, 0);
            Marshal.FreeHGlobal(blob.Data);
            blob.Data = IntPtr.Zero;
            blob.Length = 0;
        }
    }
}
