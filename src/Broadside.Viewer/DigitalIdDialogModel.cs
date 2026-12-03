using System.Security.Cryptography.X509Certificates;
using Broadside.Signatures;

namespace Broadside.Viewer;

/// <summary>
/// The state of the "create digital ID" form of a shell's signature dialog, independent of any UI framework: the name, email address,
/// key type and password of a new self-signed ID (<see cref="PdfDigitalId.CreateSelfSigned"/>), what is wrong with them, and the
/// creation itself, which always writes the ID to a password-protected PKCS #12 file the user picked (<see cref="PdfDigitalId.SavePfx"/>).
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.8.3.3 (the signer's certificate); RFC 7292 (PKCS #12). The password is held only until
/// <see cref="CreateAsync"/> or <see cref="ClearPasswords"/> runs: it is never written anywhere but into the file's encryption, and
/// never logged. A self-signed ID is trusted by no one until they choose to trust it.
/// </para>
/// <para>Single-threaded: use it from the UI thread. The browser (WebAssembly) cannot create certificates: <see cref="IsSupported"/>.</para>
/// </remarks>
public sealed class DigitalIdDialogModel
{
    /// <summary>The fewest characters a password may have.</summary>
    public const int MinimumPasswordLength = 8;

    /// <summary>The file extension of a saved digital ID, with its dot: <c>.pfx</c>.</summary>
    public const string FileExtension = ".pfx";

    private string _name = string.Empty;
    private string _email = string.Empty;
    private PdfDigitalIdKeyType _keyType = PdfDigitalIdKeyType.Rsa3072;
    private string _password = string.Empty;
    private string _confirmation = string.Empty;
    private bool _creating;

    /// <summary>Raised when a value, and so <see cref="Problem"/> or <see cref="CanCreate"/>, changed: update the form.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets a value indicating whether this platform can create digital IDs: <see langword="false"/> in the browser (WebAssembly), which
    /// has no X.509 support, where a shell does not offer the form.
    /// </summary>
    public static bool IsSupported => !OperatingSystem.IsBrowser() && !OperatingSystem.IsWasi();

    /// <summary>Gets the key types the form offers, in order: the default <see cref="PdfDigitalIdKeyType.Rsa3072"/> first.</summary>
    public static IReadOnlyList<PdfDigitalIdKeyType> KeyTypes { get; } =
    [
        PdfDigitalIdKeyType.Rsa3072,
        PdfDigitalIdKeyType.Rsa2048,
        PdfDigitalIdKeyType.Rsa4096,
        PdfDigitalIdKeyType.EcdsaP256,
        PdfDigitalIdKeyType.EcdsaP384,
    ];

    /// <summary>Gets or sets the ID's name: the certificate's common name. Required.</summary>
    public string Name
    {
        get => _name;
        set
        {
            _name = value ?? string.Empty;
            OnChanged();
        }
    }

    /// <summary>Gets or sets the ID's email address; empty for none.</summary>
    public string Email
    {
        get => _email;
        set
        {
            _email = value ?? string.Empty;
            OnChanged();
        }
    }

    /// <summary>Gets or sets the key pair to generate; <see cref="PdfDigitalIdKeyType.Rsa3072"/> by default.</summary>
    public PdfDigitalIdKeyType KeyType
    {
        get => _keyType;
        set
        {
            _keyType = value;
            OnChanged();
        }
    }

    /// <summary>Gets a value indicating whether <see cref="CreateAsync"/> is running.</summary>
    public bool IsCreating => _creating;

    /// <summary>
    /// Gets the first thing wrong with the form, as a <see cref="ViewerStrings"/> key (<c>digitalId.problem.*</c>), or
    /// <see langword="null"/> when the ID can be created.
    /// </summary>
    public string? Problem
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_name))
            {
                return "digitalId.problem.name";
            }

            if (!IsEmail(_email))
            {
                return "digitalId.problem.email";
            }

            if (_password.Length < MinimumPasswordLength)
            {
                return "digitalId.problem.password";
            }

            return string.Equals(_password, _confirmation, StringComparison.Ordinal) ? null : "digitalId.problem.mismatch";
        }
    }

    /// <summary>Gets a value indicating whether the ID can be created: nothing is wrong with the form and no creation is running.</summary>
    public bool CanCreate => !_creating && Problem is null;

    /// <summary>Gets the file name a save picker suggests: the name, without characters a file name cannot hold, and <see cref="FileExtension"/>.</summary>
    public string SuggestedFileName
    {
        get
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string name = new([.. _name.Trim().Select(c => Array.IndexOf(invalid, c) >= 0 || c is '/' or '\\' or ':' ? '_' : c)]);
            return (name.Length == 0 ? "DigitalID" : name) + FileExtension;
        }
    }

    /// <summary>Gets the <see cref="ViewerStrings"/> key of a key type's label: <c>digitalId.keyType.</c> and its name.</summary>
    /// <param name="keyType">The key type.</param>
    /// <returns>The key.</returns>
    public static string KeyTypeText(PdfDigitalIdKeyType keyType) => "digitalId.keyType." + keyType;

    /// <summary>Sets the password that protects the saved file. It is held only until the ID is created or the form is canceled.</summary>
    /// <param name="password">The password; <see langword="null"/> clears it.</param>
    public void SetPassword(string? password)
    {
        _password = password ?? string.Empty;
        OnChanged();
    }

    /// <summary>Sets the password typed a second time, which must match the password.</summary>
    /// <param name="confirmation">The password again; <see langword="null"/> clears it.</param>
    public void SetConfirmation(string? confirmation)
    {
        _confirmation = confirmation ?? string.Empty;
        OnChanged();
    }

    /// <summary>Forgets both passwords: call it when the form is canceled or closed. A shell clears its password boxes too.</summary>
    public void ClearPasswords()
    {
        _password = string.Empty;
        _confirmation = string.Empty;
        OnChanged();
    }

    /// <summary>
    /// Creates the self-signed ID (<see cref="PdfDigitalId.CreateSelfSigned"/>) and writes it to <paramref name="output"/> as a PKCS #12
    /// file protected by the password (<see cref="PdfDigitalId.SavePfx"/>). The key is generated on a thread-pool thread, as a large RSA
    /// key takes a moment. The passwords are forgotten whether or not it succeeds.
    /// </summary>
    /// <param name="output">The file the user picked, written from its current position; it is not closed.</param>
    /// <param name="cancellationToken">Cancels before the key is generated.</param>
    /// <returns>The certificate with its private key; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The form has a <see cref="Problem"/>, or a creation is already running.</exception>
    /// <exception cref="PlatformNotSupportedException">The browser (WebAssembly): <see cref="IsSupported"/> is <see langword="false"/>.</exception>
    /// <remarks>ISO 32000-2 §12.8.3.3; RFC 7292; RFC 8018 §6.2.</remarks>
    public async Task<X509Certificate2> CreateAsync(Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_creating)
        {
            throw new InvalidOperationException("A digital ID is already being created.");
        }

        if (Problem is { } problem)
        {
            throw new InvalidOperationException($"The digital ID cannot be created yet ({problem}).");
        }

        var options = new PdfDigitalIdOptions
        {
            CommonName = _name.Trim(),
            Email = string.IsNullOrWhiteSpace(_email) ? null : _email.Trim(),
            KeyType = _keyType,
        };
        string password = _password;
        _creating = true;
        ClearPasswords();
        try
        {
            X509Certificate2 id = await Task.Run(() => PdfDigitalId.CreateSelfSigned(options), cancellationToken).ConfigureAwait(true);
            try
            {
                using var pfx = new MemoryStream();
                try
                {
                    PdfDigitalId.SavePfx(id, pfx, password);
                    await output.WriteAsync(pfx.GetBuffer().AsMemory(0, (int)pfx.Length), CancellationToken.None).ConfigureAwait(true);
                    await output.FlushAsync(CancellationToken.None).ConfigureAwait(true);
                }
                finally
                {
                    System.Security.Cryptography.CryptographicOperations.ZeroMemory(pfx.GetBuffer());
                }

                return id;
            }
            catch
            {
                id.Dispose();
                throw;
            }
        }
        finally
        {
            _creating = false;
            OnChanged();
        }
    }

    /// <summary>Whether a value is empty or an address <see cref="PdfDigitalId.CreateSelfSigned"/> accepts (ASCII, no spaces, an inner <c>@</c>).</summary>
    private static bool IsEmail(string value)
    {
        string email = value.Trim();
        if (email.Length == 0)
        {
            return true;
        }

        int at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at < email.Length - 1 && System.Text.Ascii.IsValid(email) && !email.Any(char.IsWhiteSpace);
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
