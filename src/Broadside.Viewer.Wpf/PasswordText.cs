using Broadside.Security;

namespace Broadside.Viewer.Wpf;

/// <summary>What a password prompt says (issue #664).</summary>
internal static class PasswordText
{
    public static string Message(string? documentName, PdfPasswordFailure failure, int attempt)
    {
        string document = documentName is { Length: > 0 } name ? $"“{name}”" : "This document";
        return failure == PdfPasswordFailure.Incorrect || attempt > 1
            ? $"The password is incorrect. Enter the password for {(documentName is { Length: > 0 } ? document : "this document")} again."
            : $"{document} is protected by a password. Enter it to open the document.";
    }
}
