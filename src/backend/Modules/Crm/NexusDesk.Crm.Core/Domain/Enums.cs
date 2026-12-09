namespace NexusDesk.Crm.Core.Domain;

/// <summary>Whether the customer is a company or a private person (relevant for invoicing, e.g. VAT).</summary>
public enum CustomerKind
{
    Company,
    Person,
}

/// <summary>Archived customers stay in the system (old invoices refer to them) but can't be changed or invoiced.</summary>
public enum CustomerStatus
{
    Active,
    Archived,
}
