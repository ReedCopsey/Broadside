using Broadside.Security;

namespace Broadside.Viewer;

/// <summary>
/// Asks the user for the password of an encrypted document while a <see cref="DocumentSession"/> opens it
/// (<see cref="ViewerOptions.PasswordPrompt"/>). Each shell's view supplies a default one (a modal password box, a page sheet, or an
/// in-component overlay) when the app sets none.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §7.6.4.1: a reader first tries the default (empty) user password and, when that fails, prompts for a password. The
/// session asks when the open fails with <see cref="PdfPasswordException"/> and opens again with the answer, as the user or the owner
/// password (§7.6.4.3 and §7.6.4.4), up to <see cref="ViewerOptions.MaxPasswordAttempts"/> times.
/// </para>
/// <para>
/// The session never logs, caches or keeps the answer: it builds a <see cref="PdfPassword"/> from it for one open and drops both.
/// A prompt should not keep it either. A document encrypted for certificate recipients (<see cref="PdfCertificateCredentials"/>) is
/// never prompted for.
/// </para>
/// </remarks>
public interface IPasswordPrompt
{
    /// <summary>Asks for a password.</summary>
    /// <param name="documentName">The document's file name, for the prompt's title, or <see langword="null"/> when it has none (a stream).</param>
    /// <param name="failure">
    /// Why the last open failed: <see cref="PdfPasswordFailure.Required"/> on the first attempt, <see cref="PdfPasswordFailure.Incorrect"/>
    /// after a wrong password.
    /// </param>
    /// <param name="attempt">The attempt, from 1.</param>
    /// <param name="cancellationToken">Canceled when the open is.</param>
    /// <returns>The password, or <see langword="null"/> to cancel the open: it then fails with the <see cref="PdfPasswordException"/> it failed with.</returns>
    /// <remarks>
    /// ISO 32000-2 §7.6.4.1. Called on the thread that started <see cref="DocumentSession.OpenAsync(string, ViewerOptions?, CancellationToken)"/>
    /// (the UI thread), through its synchronization context; the synchronous <c>Open</c> overloads call it on their own thread and wait for it.
    /// </remarks>
    ValueTask<string?> RequestAsync(string? documentName, PdfPasswordFailure failure, int attempt, CancellationToken cancellationToken);
}
