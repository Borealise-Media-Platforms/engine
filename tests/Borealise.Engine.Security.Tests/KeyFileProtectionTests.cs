// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-09.

using System.Text;

namespace Borealise.Engine.Security.Tests;

/// <summary>The Linux protection (a user key file), tested on any system with a key file of its own.</summary>
public sealed class KeyFileProtectionTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mnvt-keyfile-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string KeyFile => Path.Combine(_folder, "keys", "local-protection.key");

    [Fact]
    public void Data_RoundTrips_OnlyForItsEntropy_AndIsNotStoredInTheClear()
    {
        var protection = new KeyFileProtection(KeyFile);
        var secret = Encoding.UTF8.GetBytes("token-123");

        var stored = protection.Protect(secret, [1, 2, 3]);

        Assert.DoesNotContain("token-123", Encoding.UTF8.GetString(stored), StringComparison.Ordinal);
        Assert.Equal(secret, protection.Unprotect(stored, [1, 2, 3]));
        Assert.Null(protection.Unprotect(stored, [9]));
        Assert.Equal(32, new FileInfo(KeyFile).Length);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(KeyFile));
        }
    }

    [Fact]
    public void AnotherKey_OrDamagedData_OrNoKeyAtAll_ReadsAsMissing()
    {
        var stored = new KeyFileProtection(KeyFile).Protect("secret"u8, [1]);
        var damaged = (byte[])stored.Clone();
        damaged[^1] ^= 0xFF;

        Assert.Null(new KeyFileProtection(KeyFile).Unprotect(damaged, [1]));
        Assert.Null(new KeyFileProtection(Path.Combine(_folder, "missing.key")).Unprotect(stored, [1]));
        Assert.Null(new KeyFileProtection(Path.Combine(_folder, "other.key")).Unprotect(new KeyFileProtection(Path.Combine(_folder, "other.key")).Protect("x"u8, [1])[..10], [1]));
        File.WriteAllBytes(KeyFile, new byte[32]); // the key changed: old data is unreadable
        Assert.Null(new KeyFileProtection(KeyFile).Unprotect(stored, [1]));
    }

    [Fact]
    public void TheKeyIsMadeOnce_AndKept()
    {
        var first = new KeyFileProtection(KeyFile).Protect("a"u8, [1]);
        var key = File.ReadAllBytes(KeyFile);

        _ = new KeyFileProtection(KeyFile).Protect("b"u8, [1]);

        Assert.Equal(key, File.ReadAllBytes(KeyFile));
        Assert.Equal("a"u8.ToArray(), new KeyFileProtection(KeyFile).Unprotect(first, [1]));
    }
}
