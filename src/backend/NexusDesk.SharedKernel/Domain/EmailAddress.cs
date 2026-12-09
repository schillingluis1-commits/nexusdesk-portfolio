using System.Net.Mail;

namespace NexusDesk.SharedKernel.Domain;

/// <summary>One email syntax check for all modules, so "valid email" means the same everywhere.</summary>
public static class EmailAddress
{
    /// <summary>
    /// True for a plain address such as "ada@example.com" (surrounding whitespace is ignored).
    /// Rejects display-name forms ("Ada &lt;ada@example.com&gt;") and hosts without a dot.
    /// </summary>
    public static bool IsValid(string? email, int maxLength = 256)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var trimmed = email.Trim();
        if (trimmed.Length > maxLength)
        {
            return false;
        }

        // MailAddress also accepts "Name <a@b.c>"; require that the parsed address is the whole input.
        return MailAddress.TryCreate(trimmed, out var address)
            && address.Address == trimmed
            && address.Host.Contains('.', StringComparison.Ordinal);
    }
}
