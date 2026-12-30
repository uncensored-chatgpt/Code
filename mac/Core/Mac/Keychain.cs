using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace NoFilterGPT.Code.Services;

// The sign-in file is encrypted with a key that only lives in the user's keychain on this Mac.
static class Keychain
{
    const string Service = "NoFilterGPT Code", Name = "Sign-in";
    static readonly object Gate = new();
    static byte[]? _key;

    public static byte[] Protect(byte[] data, bool lockIt)
    {
        const int nonce = 12, tag = 16;
        using var aes = new AesGcm(Key(create: lockIt), tag);
        if (lockIt)
        {
            var made = new byte[nonce + tag + data.Length];
            RandomNumberGenerator.Fill(made.AsSpan(0, nonce));
            aes.Encrypt(made.AsSpan(0, nonce), data, made.AsSpan(nonce + tag), made.AsSpan(nonce, tag));
            return made;
        }
        if (data.Length < nonce + tag)
            throw new CryptographicException("The sign-in file is damaged.");
        var clear = new byte[data.Length - nonce - tag];
        aes.Decrypt(data.AsSpan(0, nonce), data.AsSpan(nonce + tag), data.AsSpan(nonce, tag), clear);
        return clear;
    }

    static byte[] Key(bool create)
    {
        lock (Gate)
        {
            if (_key != null)
                return _key;
            if (!Mac.Is)
                return _key = SHA256.HashData(Encoding.UTF8.GetBytes("only for trying the Mac app on another system"));
            byte[] service = Encoding.UTF8.GetBytes(Service), name = Encoding.UTF8.GetBytes(Name);
            var error = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)service.Length, service, (uint)name.Length, name, out var size, out var at, IntPtr.Zero);
            if (error == 0)
            {
                var found = new byte[size];
                Marshal.Copy(at, found, 0, (int)size);
                SecKeychainItemFreeContent(IntPtr.Zero, at);
                if (found.Length == 32)
                    return _key = found;
                throw new CryptographicException("The keychain entry of NoFilterGPT Code is damaged.");
            }
            const int notFound = -25300;
            if (error != notFound || !create)
                throw new CryptographicException("The keychain did not give out the sign-in key (" + error + ").");
            var fresh = RandomNumberGenerator.GetBytes(32);
            error = SecKeychainAddGenericPassword(IntPtr.Zero, (uint)service.Length, service, (uint)name.Length, name, (uint)fresh.Length, fresh, IntPtr.Zero);
            if (error != 0)
                throw new CryptographicException("The keychain did not take the sign-in key (" + error + ").");
            return _key = fresh;
        }
    }

    const string Security = "/System/Library/Frameworks/Security.framework/Security";
    [DllImport(Security)] static extern int SecKeychainFindGenericPassword(IntPtr keychain, uint serviceSize, byte[] service, uint nameSize, byte[] name, out uint size, out IntPtr data, IntPtr item);
    [DllImport(Security)] static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceSize, byte[] service, uint nameSize, byte[] name, uint size, byte[] data, IntPtr item);
    [DllImport(Security)] static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);
}
