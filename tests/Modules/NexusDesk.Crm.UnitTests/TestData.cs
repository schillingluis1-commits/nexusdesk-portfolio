using NexusDesk.Crm.Core.Domain;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Crm.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    public static CustomerDetails Details(string name = "Acme GmbH", string kind = "Company") =>
        CustomerDetails.Create(kind, name, null, null, null, Address.Empty).Value;

    public static ContactDetails Contact(string lastName = "Doe") =>
        ContactDetails.Create("Jane", lastName, null, null, null).Value;

    public static Customer NewCustomer() => Customer.Create(TenantId.New(), "C-00001", Details(), Now);
}
