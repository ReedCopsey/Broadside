using System.IO.Compression;
using Broadside;
using Broadside.Diagnostics;
using Broadside.Objects;
using Broadside.Security;

/// <summary>
/// A security handler for PDF files protected with Microsoft Purview Information Protection (formerly Azure RMS), whose encryption
/// dictionary names the <c>MicrosoftIRMServices</c> handler. It reads the publishing license from the encryption dictionary, asks an
/// <see cref="IIrmLicenseDecryptor"/> (the application's calls into Microsoft's MIP SDK) for the content key and the rights the
/// signed-in user holds, and maps those rights to <see cref="PdfPermissions"/>. The engine then decrypts the file with that key, crypt
/// filters included.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.6.2 (a security handler other than the standard one) and §7.6.6 (crypt filters). The layout of the license inside a
/// Microsoft-protected file is not publicly specified: the handler looks for it under the entry names it is given, a string or a
/// stream, and those names must be checked against real files from a tenant.
/// </para>
/// <para>
/// Handlers are shared by every document an engine opens, from any thread, so this one keeps no state; whatever caching the
/// decryptor does is up to it. Writing is not supported: saving keeps the document's encryption and license as they are, or removes
/// encryption with <see cref="PdfSaveOptions.WithRemoveEncryption"/>.
/// </para>
/// </remarks>
internal sealed class MicrosoftIrmSecurityHandler : ISecurityHandler
{
    /// <summary>The handler name of Microsoft's rights-management protection.</summary>
    public static readonly CosName HandlerName = new("MicrosoftIRMServices");

    /// <summary>Recorded when the encryption dictionary holds no license where the handler looks for one.</summary>
    public static readonly DiagnosticCode LicenseNotFound = DiagnosticCode.Create("Samples.MicrosoftIrm", "LicenseNotFound", DiagnosticSeverity.Error);

    private readonly IIrmLicenseDecryptor _decryptor;
    private readonly CosName[] _licenseEntries;

    /// <summary>Initializes a new instance of the <see cref="MicrosoftIrmSecurityHandler"/> class.</summary>
    /// <param name="decryptor">Decrypts a publishing license for the signed-in user.</param>
    /// <param name="licenseEntries">The encryption dictionary entries that may hold the license, in order; <c>PublishingLicense</c> by default.</param>
    public MicrosoftIrmSecurityHandler(IIrmLicenseDecryptor decryptor, params string[] licenseEntries)
    {
        ArgumentNullException.ThrowIfNull(decryptor);
        _decryptor = decryptor;
        _licenseEntries = [.. (licenseEntries.Length == 0 ? ["PublishingLicense"] : licenseEntries).Select(name => new CosName(name))];
    }

    /// <inheritdoc/>
    public CosName Filter => HandlerName;

    /// <inheritdoc/>
    public IReadOnlyCollection<CosName> SubFilters => [];

    #region irm-authenticate
    /// <inheritdoc/>
    public SecurityHandlerResult Authenticate(SecurityHandlerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (ReadLicense(context) is not { } license)
        {
            string entries = string.Join(", ", context.EncryptionDictionary.Select(entry => "/" + entry.Key.Value));
            context.Report(LicenseNotFound, DiagnosticSeverity.Error, $"No publishing license under {string.Join(" or ", _licenseEntries.Select(name => "/" + name.Value))}; the encryption dictionary has {entries}.");
            throw new PdfEncryptionNotSupportedException(PdfEncryptionNotSupportedReason.Handler, "The rights-management license of this file has a layout this handler does not read.");
        }

        IrmLicense granted = _decryptor.Decrypt(license);
        bool owner = granted.Has(IrmRights.Owner);
        if (!owner && !granted.Has(IrmRights.View))
        {
            // The same exception a wrong password raises: the caller's credentials (here, the signed-in identity) do not open the file.
            throw new PdfPasswordException("The rights-management license does not grant this user the right to view the document.");
        }

        PdfPermissions permissions = owner ? PdfPermissions.All : Permissions(granted);
        return new SecurityHandlerResult(granted.ContentKey.Span, owner ? PdfAccessLevel.Owner : PdfAccessLevel.User, permissions, RawPermissions(permissions))
        {
            CryptFilterKeys = granted.CryptFilterKeys?.ToDictionary(entry => new CosName(entry.Key), entry => entry.Value),
        };
    }
    #endregion

    /// <summary>Maps the usage rights of a license to the permissions of ISO 32000-2 Table 22.</summary>
    /// <param name="license">The decrypted license.</param>
    /// <returns>The permissions.</returns>
    public static PdfPermissions Permissions(IrmLicense license)
    {
        ArgumentNullException.ThrowIfNull(license);
        PdfPermissions permissions = PdfPermissions.None;
        if (license.Has(IrmRights.Print))
        {
            permissions |= PdfPermissions.Print | PdfPermissions.PrintHighQuality;
        }

        if (license.Has(IrmRights.Extract))
        {
            permissions |= PdfPermissions.Extract;
        }

        if (license.Has(IrmRights.Comment))
        {
            permissions |= PdfPermissions.Annotate | PdfPermissions.FillForms;
        }

        if (license.Has(IrmRights.Edit) || license.Has(IrmRights.DocEdit))
        {
            permissions |= PdfPermissions.Modify | PdfPermissions.Annotate | PdfPermissions.FillForms | PdfPermissions.Assemble;
        }

        return permissions;
    }

    /// <summary>The permissions word a standard handler would write for these permissions (bits 7, 8 and 13 to 32 set).</summary>
    private static int RawPermissions(PdfPermissions permissions) => unchecked((int)0xFFFFF0C0) | (int)permissions;

    /// <summary>Reads the license from the first entry that holds one: a string, or a stream that is unfiltered or Flate-encoded.</summary>
    private byte[]? ReadLicense(SecurityHandlerContext context)
    {
        foreach (CosName name in _licenseEntries)
        {
            CosObject value = context.Resolve(context.EncryptionDictionary.TryGetValue(name, out CosObject? entry) ? entry : null);
            switch (value)
            {
                case CosString text when !text.Bytes.IsEmpty:
                    return text.Bytes.ToArray();
                case CosStream stream when !stream.Dictionary.ContainsKey(new CosName("Filter")):
                    return stream.EncodedData.ToArray();
                case CosStream stream when context.Resolve(stream.Dictionary[new CosName("Filter")]) is CosName { Value: "FlateDecode" }:
                    {
                        using var inflate = new ZLibStream(new MemoryStream(stream.EncodedData.ToArray()), CompressionMode.Decompress);
                        using var buffer = new MemoryStream();
                        inflate.CopyTo(buffer);
                        return buffer.ToArray();
                    }
            }
        }

        return null;
    }
}
