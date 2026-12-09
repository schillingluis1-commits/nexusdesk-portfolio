namespace NexusDesk.Catalog.Core.Domain;

/// <summary>Archived products stay in the system (invoices may refer to them) but can't be changed or newly invoiced.</summary>
public enum ProductStatus
{
    Active,
    Archived,
}
