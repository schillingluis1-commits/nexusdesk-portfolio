namespace NexusDesk.IntegrationTests.Infrastructure;

/// <summary>
/// Saves generated e-invoices when EINVOICE_SAMPLES_DIR is set, so the official validators (KoSIT for XRechnung,
/// Mustang for ZUGFeRD) can check them afterwards: scripts/validate-einvoices.sh, also run in CI.
/// </summary>
internal static class EInvoiceSamples
{
    private static readonly string? Directory = Environment.GetEnvironmentVariable("EINVOICE_SAMPLES_DIR");

    public static void Save(string name, byte[] content)
    {
        if (string.IsNullOrWhiteSpace(Directory))
        {
            return;
        }

        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllBytes(Path.Combine(Directory, name), content);
    }
}
