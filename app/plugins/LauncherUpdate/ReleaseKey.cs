namespace LauncherUpdate;

/// <summary>
/// The key that signs the launcher's releases (tools/ci/sign-release.sh signs
/// SHA256SUMS with it), compiled in: an update is only trusted if its
/// SHA256SUMS.asc verifies with this key. The release's own copy of the key
/// (any360-launcher-signing-key.asc) is never used for that. A new key means
/// a release signed with the old one that ships the new one here first.
/// </summary>
public static class ReleaseKey
{
    /// <summary>"Any360 Launcher releases", Ed25519, created 2026-11-18, expires 2029-11-17.</summary>
    public const string Fingerprint = "1811C0DEF11FC4A3D25D58D69A5071678D0C90AD";

    public const string Armored = """
-----BEGIN PGP PUBLIC KEY BLOCK-----

mDMEav3qNxYJKwYBBAHaRw8BAQdAKl6JmSQMGtPeqZ1ALgiFve584HXvU1jTp+Ol
zkj9QlG0GEFueTM2MCBMYXVuY2hlciByZWxlYXNlc4iWBBMWCAA+FiEEGBHA3vEf
xKPSXVjWmlBxZ40MkK0FAmr96jcCGwMFCQWjmoAFCwkIBwIGFQoJCAsCBBYCAwEC
HgECF4AACgkQmlBxZ40MkK1q3gD+M2K5YjmQR9tCJpRRDMB2CQZQ7czenhW+Nhec
pzBUd74BANhjGli95azAI6xq1yT4gLMS5msYVP/+oBFMEy5T6+MF
=1Q7Z
-----END PGP PUBLIC KEY BLOCK-----
""";

    /// <summary>The key, read once; its fingerprint must be <see cref="Fingerprint"/>.</summary>
    public static OpenPgp.PublicKey Key { get; } = Load();

    private static OpenPgp.PublicKey Load()
    {
        var key = OpenPgp.ReadPublicKey(Armored) ?? throw new InvalidOperationException("release key unreadable");
        return key.Fingerprint == Fingerprint ? key : throw new InvalidOperationException($"release key fingerprint {key.Fingerprint}");
    }
}
