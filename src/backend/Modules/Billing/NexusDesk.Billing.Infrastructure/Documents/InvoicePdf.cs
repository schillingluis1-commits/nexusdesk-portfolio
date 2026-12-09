using System.Globalization;
using NexusDesk.Billing.Core.Domain;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NexusDesk.Billing.Infrastructure.Documents;

/// <summary>
/// Lays out an invoice as an A4 PDF in the invoice's language, following the usual German business letter
/// (sender line and address window top left, invoice data top right, company details in the footer).
/// Issued invoices are rendered as PDF/A-3b, the archival format ZUGFeRD requires; drafts as a marked preview.
/// </summary>
internal static class InvoicePdf
{
    private const float BaseFontSize = 9.5f;
    private static readonly Color Muted = Colors.Grey.Darken1;
    private static readonly Color Line = Colors.Grey.Lighten1;

    /// <param name="issuer">The frozen issuer for issued invoices; the current company details for a draft preview.</param>
    public static byte[] Render(Invoice invoice, Issuer issuer, PrecedingInvoice? preceding)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(issuer);

        var texts = DocumentTexts.For(invoice.Language);
        var isDraft = invoice.Status == InvoiceStatus.Draft;
        var isCancellation = invoice.Kind == InvoiceKind.Cancellation;
        var title = isCancellation ? texts.Cancellation : texts.Invoice;

        var document = Document
            .Create(container => container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(20, Unit.Millimetre);
                page.MarginTop(15, Unit.Millimetre);
                page.MarginBottom(12, Unit.Millimetre);
                page.DefaultTextStyle(style => style.FontSize(BaseFontSize).FontColor(Colors.Grey.Darken4));

                page.Header().Element(header => Header(header, invoice, issuer, texts, isDraft));
                page.Content().PaddingTop(8, Unit.Millimetre).Element(content => Content(content, invoice, issuer, preceding, texts, title, isDraft));
                page.Footer().Element(footer => Footer(footer, issuer, texts));
            }))
            .WithMetadata(new DocumentMetadata
            {
                Title = isDraft ? $"{title} ({texts.DraftMark})" : $"{title} {invoice.Number}",
                Author = issuer.Name ?? string.Empty,
                Subject = $"{title} {invoice.Number} – {invoice.Recipient.Name}",
                Creator = "NexusDesk",
                Language = texts.Culture.Name,
                CreationDate = invoice.UpdatedAt,
                ModifiedDate = invoice.UpdatedAt,
            });

        if (!isDraft)
        {
            document = document.WithSettings(new DocumentSettings { PDFA_Conformance = PDFA_Conformance.PDFA_3B });
        }

        return document.GeneratePdf();
    }

    private static void Header(IContainer container, Invoice invoice, Issuer issuer, DocumentTexts texts, bool isDraft)
    {
        container.Column(column =>
        {
            if (isDraft)
            {
                column.Item().Background(Colors.Red.Lighten4).Padding(4).AlignCenter()
                    .Text(texts.DraftMark).Bold().FontColor(Colors.Red.Darken3);
            }

            column.Item().AlignRight().Text(issuer.Name ?? string.Empty).FontSize(16).Bold();
        });
    }

    private static void Content(
        IContainer container, Invoice invoice, Issuer issuer, PrecedingInvoice? preceding, DocumentTexts texts, string title, bool isDraft)
    {
        var currency = invoice.Currency;
        container.Column(column =>
        {
            column.Spacing(4, Unit.Millimetre);

            column.Item().Row(row =>
            {
                // Address window: return address in small print, then the recipient.
                row.RelativeItem(1).Column(address =>
                {
                    address.Item().Text(SenderLine(issuer)).FontSize(7).FontColor(Muted).Underline();
                    address.Item().PaddingTop(2, Unit.Millimetre).Text(invoice.Recipient.Name).Bold();
                    if (invoice.Recipient.Street is not null)
                    {
                        address.Item().Text(invoice.Recipient.Street);
                    }

                    address.Item().Text($"{invoice.Recipient.PostalCode} {invoice.Recipient.City}".Trim());
                    if (invoice.Recipient.Country is not null && invoice.Recipient.Country != issuer.Country)
                    {
                        address.Item().Text(CountryName(invoice.Recipient.Country, texts));
                    }
                });

                row.ConstantItem(78, Unit.Millimetre).Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(32, Unit.Millimetre);
                        columns.RelativeColumn();
                    });

                    void Meta(string label, string? value)
                    {
                        if (string.IsNullOrEmpty(value))
                        {
                            return;
                        }

                        table.Cell().Text(label).FontColor(Muted);
                        table.Cell().AlignRight().Text(value);
                    }

                    Meta(invoice.Kind == InvoiceKind.Cancellation ? texts.CancellationNumber : texts.InvoiceNumber, invoice.Number ?? "—");
                    Meta(texts.Date, isDraft ? "—" : texts.FormatDate(invoice.IssueDate));
                    if (invoice.ServiceEndDate is not null)
                    {
                        Meta(texts.ServicePeriod, $"{texts.FormatDate(invoice.ServiceDate)} – {texts.FormatDate(invoice.ServiceEndDate)}");
                    }
                    else
                    {
                        Meta(texts.ServiceDate, texts.FormatDate(invoice.ServiceDate));
                    }

                    Meta(texts.CustomerNumber, invoice.Recipient.CustomerNumber);
                    Meta(texts.YourReference, invoice.BuyerReference);
                    Meta(texts.CustomerVatId, invoice.Recipient.VatId);
                });
            });

            column.Item().PaddingTop(6, Unit.Millimetre).Text($"{title} {invoice.Number}".Trim()).FontSize(15).Bold();

            if (invoice.Kind == InvoiceKind.Cancellation && preceding is not null)
            {
                column.Item().Text(string.Format(texts.Culture, texts.CancelsInvoice, preceding.Number, texts.FormatDate(preceding.IssueDate)));
            }
            else
            {
                column.Item().Text(texts.Greeting);
            }

            column.Item().Element(lines => Lines(lines, invoice, texts));
            column.Item().AlignRight().Width(80, Unit.Millimetre).Element(totals => Totals(totals, invoice, texts, currency));

            var vatNote = texts.VatNote(invoice.VatTreatment);
            if (vatNote is not null)
            {
                column.Item().Text(vatNote).Bold();
            }

            if (invoice.Notes is not null)
            {
                column.Item().Text(invoice.Notes);
            }

            if (invoice.Kind == InvoiceKind.Invoice && invoice.TotalGross > 0)
            {
                var due = isDraft ? "—" : texts.FormatDate(invoice.DueDate);
                column.Item().Text(invoice.Number is null
                    ? string.Format(texts.Culture, texts.PaymentDue, due)
                    : string.Format(texts.Culture, texts.PaymentDueWithReference, due, invoice.Number));
            }
        });
    }

    private static void Lines(IContainer container, Invoice invoice, DocumentTexts texts)
    {
        var showVat = invoice.VatTreatment == VatTreatment.Standard;
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(10, Unit.Millimetre);
                columns.RelativeColumn();
                columns.ConstantColumn(26, Unit.Millimetre);
                columns.ConstantColumn(26, Unit.Millimetre);
                if (showVat)
                {
                    columns.ConstantColumn(13, Unit.Millimetre);
                }

                columns.ConstantColumn(26, Unit.Millimetre);
            });

            table.Header(header =>
            {
                header.Cell().Element(HeaderCell).Text(texts.Position);
                header.Cell().Element(HeaderCell).Text(texts.Description);
                header.Cell().Element(HeaderCell).AlignRight().Text(texts.Quantity);
                header.Cell().Element(HeaderCell).AlignRight().Text(texts.UnitPrice);
                if (showVat)
                {
                    header.Cell().Element(HeaderCell).AlignRight().Text(texts.Vat);
                }

                header.Cell().Element(HeaderCell).AlignRight().Text(texts.Amount);
            });

            foreach (var line in invoice.Lines.OrderBy(l => l.Position))
            {
                table.Cell().Element(BodyCell).Text(line.Position.ToString(CultureInfo.InvariantCulture));
                table.Cell().Element(BodyCell).Text(line.Description);
                table.Cell().Element(BodyCell).AlignRight().Text($"{texts.FormatNumber(line.Quantity)} {texts.UnitName(line.Unit)}");
                table.Cell().Element(BodyCell).AlignRight().Text(texts.FormatMoney(line.UnitPrice, invoice.Currency, 4));
                if (showVat)
                {
                    table.Cell().Element(BodyCell).AlignRight().Text($"{texts.FormatRate(line.TaxRate)} %");
                }

                table.Cell().Element(BodyCell).AlignRight().Text(texts.FormatMoney(line.NetAmount, invoice.Currency));
            }
        });

        static IContainer HeaderCell(IContainer cell) =>
            cell.BorderBottom(1).BorderColor(Colors.Grey.Darken2).PaddingVertical(3).DefaultTextStyle(style => style.Bold());

        static IContainer BodyCell(IContainer cell) => cell.BorderBottom(0.5f).BorderColor(Line).PaddingVertical(3);
    }

    private static void Totals(IContainer container, Invoice invoice, DocumentTexts texts, string currency)
    {
        var groups = InvoiceTotals.TaxGroups(invoice.VatTreatment, invoice.Lines.Select(l => (l.NetAmount, l.TaxRate)));
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.ConstantColumn(30, Unit.Millimetre);
            });

            table.Cell().PaddingVertical(2).Text(texts.NetTotal);
            table.Cell().PaddingVertical(2).AlignRight().Text(texts.FormatMoney(invoice.TotalNet, currency));
            if (invoice.VatTreatment == VatTreatment.Standard)
            {
                foreach (var group in groups)
                {
                    table.Cell().PaddingVertical(2).Text(string.Format(texts.Culture, texts.VatLine, texts.FormatRate(group.Rate)));
                    table.Cell().PaddingVertical(2).AlignRight().Text(texts.FormatMoney(group.Tax, currency));
                }
            }

            table.Cell().BorderTop(1.5f).PaddingVertical(3).Text(texts.Total).Bold();
            table.Cell().BorderTop(1.5f).PaddingVertical(3).AlignRight().Text(texts.FormatMoney(invoice.TotalGross, currency)).Bold();
        });
    }

    private static void Footer(IContainer container, Issuer issuer, DocumentTexts texts)
    {
        container.Column(column =>
        {
            column.Item().BorderTop(0.5f).BorderColor(Line).PaddingTop(4).DefaultTextStyle(style => style.FontSize(7.5f)).Row(row =>
            {
                row.Spacing(5, Unit.Millimetre);
                row.RelativeItem(4).Column(company =>
                {
                    company.Item().Text(issuer.Name ?? string.Empty).Bold();
                    company.Item().Text(issuer.Street ?? string.Empty);
                    company.Item().Text($"{issuer.PostalCode} {issuer.City}".Trim());
                });
                row.RelativeItem(5).Column(contact =>
                {
                    FooterLine(contact, texts.Phone, issuer.Phone);
                    FooterLine(contact, texts.Email, issuer.Email);
                    FooterLine(contact, texts.VatId, issuer.VatId);
                    FooterLine(contact, texts.TaxNumber, issuer.TaxNumber);
                });
                row.RelativeItem(5).Column(bank =>
                {
                    if (issuer.BankName is not null)
                    {
                        bank.Item().Text(issuer.BankName);
                    }

                    FooterLine(bank, texts.Iban, issuer.Iban is null ? null : FormatIban(issuer.Iban));
                    FooterLine(bank, texts.Bic, issuer.Bic);
                });
            });

            column.Item().PaddingTop(3).AlignCenter().Text(text =>
            {
                var parts = texts.Page.Split(["{0}", "{1}"], StringSplitOptions.None);
                text.Span(parts[0]);
                text.CurrentPageNumber();
                text.Span(parts[1]);
                text.TotalPages();
                text.Span(parts[2]);
            });
        });

        static void FooterLine(ColumnDescriptor column, string label, string? value)
        {
            if (value is not null)
            {
                column.Item().Text($"{label}: {value}");
            }
        }
    }

    private static string SenderLine(Issuer issuer) =>
        string.Join(" · ", new[] { issuer.Name, issuer.Street, $"{issuer.PostalCode} {issuer.City}".Trim() }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

    /// <summary>IBANs are printed in groups of four (DE89 3704 0044 …).</summary>
    private static string FormatIban(string iban) =>
        string.Join(' ', Enumerable.Range(0, (iban.Length + 3) / 4).Select(i => iban.Substring(i * 4, Math.Min(4, iban.Length - (i * 4)))));

    /// <summary>Country names in the document's language, upper-case as in a postal address ("FRANKREICH").</summary>
    private static string CountryName(string code, DocumentTexts texts)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            // RegionInfo.DisplayName is localized to the current UI culture (ICU).
            CultureInfo.CurrentUICulture = texts.Culture;
            return new RegionInfo(code).DisplayName.ToUpper(texts.Culture);
        }
        catch (ArgumentException)
        {
            return code;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
