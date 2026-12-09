using NexusDesk.Crm.Core.Domain;
using static NexusDesk.Crm.UnitTests.TestData;

namespace NexusDesk.Crm.UnitTests;

public class CustomerTests
{
    [Fact]
    public void Create_IsActiveWithoutContacts()
    {
        var customer = NewCustomer();

        Assert.Equal(CustomerStatus.Active, customer.Status);
        Assert.Equal("C-00001", customer.Number);
        Assert.Empty(customer.Contacts);
        Assert.Equal(Now, customer.UpdatedAt);
    }

    [Fact]
    public void Update_ReplacesDetailsAndRecordsTime()
    {
        var customer = NewCustomer();
        var later = Now.AddHours(1);

        var result = customer.Update(Details("Acme AG"), later);

        Assert.True(result.IsSuccess);
        Assert.Equal("Acme AG", customer.Name);
        Assert.Equal(later, customer.UpdatedAt);
    }

    [Fact]
    public void ArchivedCustomer_CannotBeChanged()
    {
        var customer = NewCustomer();
        customer.Archive(Now);

        Assert.Equal(CrmErrors.CustomerArchived, customer.Update(Details("New"), Now).Error);
        Assert.Equal(CrmErrors.CustomerArchived, customer.AddContact(Contact(), false, Now).Error);
        Assert.Equal("Acme GmbH", customer.Name);
    }

    [Fact]
    public void Reactivate_AllowsChangesAgain()
    {
        var customer = NewCustomer();
        customer.Archive(Now);

        customer.Reactivate(Now);

        Assert.Equal(CustomerStatus.Active, customer.Status);
        Assert.True(customer.Update(Details("New"), Now).IsSuccess);
    }

    [Fact]
    public void ArchiveAndReactivate_AreIdempotent()
    {
        var customer = NewCustomer();
        var later = Now.AddDays(1);

        customer.Reactivate(later); // already active: no change
        Assert.Equal(Now, customer.UpdatedAt);

        customer.Archive(later);
        customer.Archive(later.AddDays(1)); // already archived: no change
        Assert.Equal(later, customer.UpdatedAt);
    }

    [Fact]
    public void AddingAPrimaryContact_DemotesThePreviousOne()
    {
        var customer = NewCustomer();
        var first = customer.AddContact(Contact("First"), isPrimary: true, Now).Value;

        var second = customer.AddContact(Contact("Second"), isPrimary: true, Now).Value;

        Assert.False(customer.Contacts.Single(c => c.Id == first).IsPrimary);
        Assert.True(customer.Contacts.Single(c => c.Id == second).IsPrimary);
    }

    [Fact]
    public void UpdatingAContactToPrimary_DemotesTheOthers()
    {
        var customer = NewCustomer();
        customer.AddContact(Contact("First"), isPrimary: true, Now);
        var second = customer.AddContact(Contact("Second"), isPrimary: false, Now).Value;

        customer.UpdateContact(second, Contact("Second"), isPrimary: true, Now);

        Assert.Equal(second, customer.Contacts.Single(c => c.IsPrimary).Id);
    }

    [Fact]
    public void ContactChanges_TouchTheCustomer()
    {
        var customer = NewCustomer();
        var later = Now.AddMinutes(5);

        customer.AddContact(Contact(), false, later);

        Assert.Equal(later, customer.UpdatedAt);
    }

    [Fact]
    public void UnknownContact_IsNotFound()
    {
        var customer = NewCustomer();
        var unknown = ContactId.New();

        Assert.Equal(CrmErrors.ContactNotFound, customer.UpdateContact(unknown, Contact(), false, Now).Error);
        Assert.Equal(CrmErrors.ContactNotFound, customer.RemoveContact(unknown, Now).Error);
    }

    [Fact]
    public void RemoveContact_RemovesIt()
    {
        var customer = NewCustomer();
        var id = customer.AddContact(Contact(), true, Now).Value;

        Assert.True(customer.RemoveContact(id, Now).IsSuccess);
        Assert.Empty(customer.Contacts);
    }

    [Fact]
    public void Contacts_AreLimited()
    {
        var customer = NewCustomer();
        for (var i = 0; i < Customer.MaxContacts; i++)
        {
            customer.AddContact(Contact(), false, Now);
        }

        Assert.Equal(CrmErrors.ContactLimitReached, customer.AddContact(Contact(), false, Now).Error);
    }

    [Fact]
    public void FailedChange_DoesNotTouchTheCustomer()
    {
        var customer = NewCustomer();

        customer.RemoveContact(ContactId.New(), Now.AddDays(1));

        Assert.Equal(Now, customer.UpdatedAt);
    }
}
