using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace RhinoSceneFlow.Plugin;

internal static class GeminiCredential
{
    private const string KeychainService = "RhinoSceneFlow Gemini API";
    private const string SecurityFramework = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private static string WindowsPath => Path.Combine(InstallationContext.ProductData, "credentials", "gemini-api-key.dpapi");

    internal static bool Exists()
    {
        if (OperatingSystem.IsWindows()) return File.Exists(WindowsPath);
        if (!OperatingSystem.IsMacOS()) return false;
        int status = FindKeychainItem(IntPtr.Zero, KeychainService.Length, KeychainService, 0, null,
            IntPtr.Zero, IntPtr.Zero, out IntPtr item);
        if (item != IntPtr.Zero) Release(item);
        return status == 0;
    }

    internal static void Save(string key)
    {
        if (key.Length is < 1 or > 1024 || key.Any(char.IsWhiteSpace))
            throw new ArgumentException("Enter a Gemini API key without spaces.");
        if (OperatingSystem.IsWindows()) SaveWindows(key);
        else if (OperatingSystem.IsMacOS()) SaveMac(key);
        else throw new PlatformNotSupportedException();
    }

    private static void SaveWindows(string key)
    {
        var bytes = Encoding.Unicode.GetBytes(key);
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        var input = new DataBlob { Length = bytes.Length, Data = pin.AddrOfPinnedObject() };
        var output = new DataBlob();
        string temporary = WindowsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            // Same current-user protection and hex file format as Save-GeminiApiKey.ps1.
            if (!Protect(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            var encrypted = new byte[output.Length];
            Marshal.Copy(output.Data, encrypted, 0, encrypted.Length);
            Directory.CreateDirectory(Path.GetDirectoryName(WindowsPath)!);
            File.WriteAllText(temporary, Convert.ToHexString(encrypted), Encoding.ASCII);
            File.Move(temporary, WindowsPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            pin.Free();
            if (output.Data != IntPtr.Zero) Free(output.Data);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static void SaveMac(string key)
    {
        const int itemNotFound = -25300;
        var bytes = Encoding.UTF8.GetBytes(key);
        IntPtr item = IntPtr.Zero;
        try
        {
            int status = FindKeychainItem(IntPtr.Zero, KeychainService.Length, KeychainService, 0, null,
                IntPtr.Zero, IntPtr.Zero, out item);
            if (status == 0) status = ModifyKeychainItem(item, IntPtr.Zero, bytes.Length, bytes);
            else if (status == itemNotFound)
                status = AddKeychainItem(IntPtr.Zero, KeychainService.Length, KeychainService,
                    Encoding.UTF8.GetByteCount(Environment.UserName), Environment.UserName, bytes.Length, bytes, IntPtr.Zero);
            if (status != 0) throw new IOException($"Keychain returned status {status}.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
            if (item != IntPtr.Zero) Release(item);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        internal int Length;
        internal IntPtr Data;
    }

    [DllImport("crypt32.dll", EntryPoint = "CryptProtectData", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Protect(ref DataBlob input, string? description, IntPtr entropy, IntPtr reserved,
        IntPtr prompt, int flags, out DataBlob output);

    [DllImport("kernel32.dll", EntryPoint = "LocalFree")]
    private static extern IntPtr Free(IntPtr memory);

    [DllImport(SecurityFramework, EntryPoint = "SecKeychainFindGenericPassword")]
    private static extern int FindKeychainItem(IntPtr keychain, int serviceLength, [MarshalAs(UnmanagedType.LPUTF8Str)] string service,
        int accountLength, [MarshalAs(UnmanagedType.LPUTF8Str)] string? account, IntPtr passwordLength, IntPtr password, out IntPtr item);

    [DllImport(SecurityFramework, EntryPoint = "SecKeychainAddGenericPassword")]
    private static extern int AddKeychainItem(IntPtr keychain, int serviceLength, [MarshalAs(UnmanagedType.LPUTF8Str)] string service,
        int accountLength, [MarshalAs(UnmanagedType.LPUTF8Str)] string account, int passwordLength, byte[] password, IntPtr item);

    [DllImport(SecurityFramework, EntryPoint = "SecKeychainItemModifyAttributesAndData")]
    private static extern int ModifyKeychainItem(IntPtr item, IntPtr attributes, int passwordLength, byte[] password);

    [DllImport(CoreFoundation, EntryPoint = "CFRelease")]
    private static extern void Release(IntPtr item);
}
