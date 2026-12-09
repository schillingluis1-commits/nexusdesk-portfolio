using Microsoft.EntityFrameworkCore;
using NexusDesk.Crm.Core.Domain;
using NexusDesk.Crm.Infrastructure.Persistence;
using NexusDesk.Http;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Infrastructure.Endpoints;

/// <summary>Read side of the CRM module: projects straight into DTOs, tenant query filters apply.</summary>
internal sealed class CrmQueries(CrmDbContext db)
{
    /// <summary>
    /// Customers ordered by name, one page at a time. Keyset pagination: the cursor holds the sort key of the
    /// last row, so page 500 costs the same as page 1 (no OFFSET). One query per page, primary contact included.
    /// </summary>
    public async Task<Result<CustomerListResponse>> ListAsync(
        string? search, string? status, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var query = db.Customers.AsNoTracking();

        switch (ListQueries.ParseStatus(status))
        {
            case StatusFilter.Active:
                query = query.Where(c => c.Status == CustomerStatus.Active);
                break;
            case StatusFilter.Archived:
                query = query.Where(c => c.Status == CustomerStatus.Archived);
                break;
            case StatusFilter.All:
                break;
            default:
                return CrmErrors.StatusFilterInvalid;
        }

        if (ListQueries.ContainsPattern(search) is { } pattern)
        {
            query = query.Where(c => EF.Functions.Like(EF.Property<string>(c, CrmDbContext.SearchText), pattern, "\\"));
        }

        if (cursor is not null)
        {
            if (ListQueries.DecodeCursor<Cursor>(cursor) is not { Name: not null, Number: not null } after)
            {
                return CrmErrors.CursorInvalid;
            }

            // Translated to SQL "<" / ">" under the database collation, the same one ORDER BY uses below.
#pragma warning disable CA1309 // Ordinal overloads don't translate to SQL; .NET never evaluates this.
            query = query.Where(c =>
                string.Compare(EF.Property<string>(c, CrmDbContext.SortName), after.Name) > 0
                || (EF.Property<string>(c, CrmDbContext.SortName) == after.Name && string.Compare(c.Number, after.Number) > 0));
#pragma warning restore CA1309
        }

        var pageSize = ListQueries.PageSize(limit);
        var rows = await query
            .OrderBy(c => EF.Property<string>(c, CrmDbContext.SortName))
            .ThenBy(c => c.Number)
            .Select(c => new
            {
                c.Id,
                c.Number,
                c.Kind,
                c.Name,
                c.Email,
                c.Phone,
                c.BillingAddress.City,
                c.Status,
                SortName = EF.Property<string>(c, CrmDbContext.SortName),
                Primary = c.Contacts.Where(x => x.IsPrimary).Select(x => new { x.FirstName, x.LastName }).FirstOrDefault(),
            })
            .Take(pageSize + 1) // one extra row tells whether there is a next page
            .ToListAsync(cancellationToken);

        var page = rows.Take(pageSize).ToList();
        var nextCursor = rows.Count > pageSize ? ListQueries.EncodeCursor(new Cursor(page[^1].SortName, page[^1].Number)) : null;

        var items = page
            .Select(r => new CustomerSummaryResponse(
                r.Id.Value, r.Number, r.Kind.ToString(), r.Name, r.Email, r.Phone, r.City, r.Status.ToString(),
                r.Primary is null ? null : FullName(r.Primary.FirstName, r.Primary.LastName)))
            .ToList();

        return new CustomerListResponse(items, nextCursor);
    }

    /// <summary>One customer with its contacts (primary first), in a single query.</summary>
    public async Task<CustomerDetailResponse?> GetAsync(CustomerId id, CancellationToken cancellationToken)
    {
        var row = await db.Customers
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new
            {
                c.Id,
                c.Number,
                c.Kind,
                c.Name,
                c.VatId,
                c.Email,
                c.Phone,
                c.BillingAddress.Street,
                c.BillingAddress.PostalCode,
                c.BillingAddress.City,
                c.BillingAddress.Country,
                c.Language,
                c.Status,
                c.CreatedAt,
                c.UpdatedAt,
                Version = EF.Property<uint>(c, CrmDbContext.Version),
                Contacts = c.Contacts
                    .OrderByDescending(x => x.IsPrimary).ThenBy(x => x.LastName).ThenBy(x => x.FirstName)
                    .Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.Phone, x.Position, x.IsPrimary })
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        return new CustomerDetailResponse(
            row.Id.Value,
            row.Number,
            row.Kind.ToString(),
            row.Name,
            row.VatId,
            row.Email,
            row.Phone,
            new AddressDto(row.Street, row.PostalCode, row.City, row.Country),
            row.Language,
            row.Status.ToString(),
            row.CreatedAt,
            row.UpdatedAt,
            row.Version,
            row.Contacts
                .Select(x => new ContactResponse(x.Id.Value, x.FirstName, x.LastName, x.Email, x.Phone, x.Position, x.IsPrimary))
                .ToList());
    }

    private static string FullName(string? firstName, string lastName) =>
        string.IsNullOrEmpty(firstName) ? lastName : $"{firstName} {lastName}";

    private sealed record Cursor(string Name, string Number);
}
