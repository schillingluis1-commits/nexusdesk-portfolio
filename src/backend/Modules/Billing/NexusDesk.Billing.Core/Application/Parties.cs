using NexusDesk.Billing.Core.Domain;
using NexusDesk.Crm.Contracts;
using NexusDesk.Identity.Contracts;

namespace NexusDesk.Billing.Core.Application;

/// <summary>Turns what the other modules report about customers and the company into Billing's own copies.</summary>
public static class Parties
{
    public static Recipient ToRecipient(CustomerInfo customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        return new(customer.Number, customer.Name, customer.VatId, customer.Street, customer.PostalCode, customer.City, customer.Country,
            customer.Email);
    }

    public static Issuer ToIssuer(CompanyInfo company)
    {
        ArgumentNullException.ThrowIfNull(company);
        return new(company.Name, company.Street, company.PostalCode, company.City, company.Country, company.VatId, company.TaxNumber,
            company.Email, company.Phone, company.Iban, company.Bic, company.BankName, company.SmallBusiness);
    }
}
