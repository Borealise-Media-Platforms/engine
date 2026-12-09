// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-11-30.

using System.Security.Cryptography;

namespace Borealise.Engine.Security;

/// <summary>
/// Local protection where there is no DPAPI (Linux): AES-GCM with a random key kept in a file only the user can read
/// (0600, in a 0700 folder), and a subkey per purpose. Another account cannot read the key; a copied data file is
/// useless without it. Like DPAPI, it does not stop code running as the same user.
/// </summary>
public sealed class KeyFileProtection(string keyFile)
{
    private const byte Version = 1;
    private const int KeySize = 32, NonceSize = 12, TagSize = 16, HeaderSize = 1 + NonceSize + TagSize;

    /// <summary>The key file for the current user: <c>~/.local/share/Borealise.Engine/local-protection.key</c> (XDG_DATA_HOME).</summary>
    public static string DefaultKeyFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Borealise.Engine", "local-protection.key");

    public byte[] Protect(ReadOnlySpan<byte> data, byte[] entropy)
    {
        var output = new byte[HeaderSize + data.Length];
        output[0] = Version;
        var nonce = output.AsSpan(1, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(Subkey(LoadOrCreateKey(), entropy), TagSize);
        aes.Encrypt(nonce, data, output.AsSpan(HeaderSize), output.AsSpan(1 + NonceSize, TagSize));
        return output;
    }

    /// <summary>The plain data; null when it was not protected with this key and entropy, or is damaged.</summary>
    public byte[]? Unprotect(byte[] data, byte[] entropy)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < HeaderSize || data[0] != Version || ReadKey() is not { } key)
        {
            return null;
        }

        var plain = new byte[data.Length - HeaderSize];
        try
        {
            using var aes = new AesGcm(Subkey(key, entropy), TagSize);
            aes.Decrypt(data.AsSpan(1, NonceSize), data.AsSpan(HeaderSize), data.AsSpan(1 + NonceSize, TagSize), plain);
            return plain;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null; // another key, another purpose, or damaged: the caller treats it as missing
        }
    }

    private static byte[] Subkey(byte[] key, byte[] entropy) => HMACSHA256.HashData(key, entropy);

    private byte[]? ReadKey()
    {
        try
        {
            return File.Exists(keyFile) && File.ReadAllBytes(keyFile) is { Length: KeySize } key ? key : null;
        }
        catch (UnauthorizedAccessException)
        {
            return null; // another user's key
        }
    }

    private byte[] LoadOrCreateKey()
    {
        if (ReadKey() is { } existing)
        {
            return existing;
        }

        var folder = Path.GetDirectoryName(keyFile)!;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var key = RandomNumberGenerator.GetBytes(KeySize);
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using var stream = new FileStream(keyFile, options);
            stream.Write(key);
            return key;
        }
        catch (IOException) when (ReadKey() is { } raced)
        {
            return raced; // another process created it first: use that one
        }
    }
}
