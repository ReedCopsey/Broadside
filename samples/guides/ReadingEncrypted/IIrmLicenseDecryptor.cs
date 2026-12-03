/// <summary>
/// Decrypts a rights-management publishing license for the signed-in user. An application implements it with Microsoft's MIP SDK
/// (its protection engine consumes the license and returns the user's rights); the sample's <see cref="FakeIrmLicenseDecryptor"/>
/// stands in for it so the sample builds and runs without a tenant.
/// </summary>
internal interface IIrmLicenseDecryptor
{
    /// <summary>Decrypts a publishing license.</summary>
    /// <param name="publishingLicense">The license as the file stores it.</param>
    /// <returns>The content key and the rights the user holds.</returns>
    /// <exception cref="Broadside.Security.PdfPasswordException">The license grants this user nothing.</exception>
    IrmLicense Decrypt(ReadOnlySpan<byte> publishingLicense);
}

/// <summary>What a decrypted license grants: the content key, the usage rights, and keys of crypt filters that do not use the content key.</summary>
/// <param name="ContentKey">The key the file is encrypted with (the file encryption key of ISO 32000-2 §7.6.3).</param>
/// <param name="Rights">The usage rights, such as <c>VIEW</c> and <c>PRINT</c> (<see cref="IrmRights"/>).</param>
internal sealed record IrmLicense(ReadOnlyMemory<byte> ContentKey, IReadOnlyCollection<string> Rights)
{
    /// <summary>Gets keys by crypt filter name for filters with keys of their own (§7.6.6), or <see langword="null"/>.</summary>
    public IReadOnlyDictionary<string, ReadOnlyMemory<byte>>? CryptFilterKeys { get; init; }

    /// <summary>Returns whether the license grants <paramref name="right"/>, ignoring case.</summary>
    public bool Has(string right) => Rights.Contains(right, StringComparer.OrdinalIgnoreCase);
}

/// <summary>The usage rights of Microsoft's rights management that map to PDF permissions.</summary>
internal static class IrmRights
{
    public const string View = "VIEW";
    public const string Print = "PRINT";
    public const string Extract = "EXTRACT";
    public const string Edit = "EDIT";
    public const string DocEdit = "DOCEDIT";
    public const string Comment = "COMMENT";
    public const string Owner = "OWNER";
}
