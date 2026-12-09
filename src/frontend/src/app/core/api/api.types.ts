// Friendly names for the API types. The types themselves are generated from the backend's OpenAPI
// document (src/frontend/openapi/nexusdesk-api.json) into schema.d.ts by `npm run generate:api`:
// never edit schema.d.ts by hand. CI fails when it is out of date.
import type { components } from './schema';

type Schemas = components['schemas'];

// Identity
export type Me = Schemas['MeResponse'];
export type Member = Schemas['MemberResponse'];
export type LoginRequest = Schemas['LoginRequest'];
export type RegisterRequest = Schemas['RegisterRequest'];
export type Company = Schemas['CompanyResponse'];
export type CompanyRequest = Schemas['CompanyRequest'];

// CRM
export type Address = Schemas['AddressDto'];
export type CustomerRequest = Schemas['CustomerRequest'];
export type ContactRequest = Schemas['ContactRequest'];
export type Contact = Schemas['ContactResponse'];
export type CustomerDetail = Schemas['CustomerDetailResponse'];
export type CustomerSummary = Schemas['CustomerSummaryResponse'];
export type CustomerPage = Schemas['CustomerListResponse'];

// Catalog
export type ProductRequest = Schemas['ProductRequest'];
export type ProductDetail = Schemas['ProductDetailResponse'];
export type ProductSummary = Schemas['ProductSummaryResponse'];
export type ProductPage = Schemas['ProductListResponse'];

// Billing
export type Invoice = Schemas['InvoiceDetailResponse'];
export type InvoiceSummary = Schemas['InvoiceSummaryResponse'];
export type InvoicePage = Schemas['InvoiceListResponse'];
export type InvoiceLine = Schemas['InvoiceLineResponse'];
export type InvoiceDraftRequest = Schemas['InvoiceDraftRequest'];
export type InvoiceLineRequest = Schemas['InvoiceLineRequest'];
export type PaymentRequest = Schemas['PaymentRequest'];
export type InvoiceStatusFilter = 'all' | 'draft' | 'open' | 'paid' | 'cancelled';
export type PaymentMethod = 'BankTransfer' | 'Cash' | 'Card' | 'Other';
export type VatTreatment = 'Standard' | 'SmallBusiness' | 'ReverseCharge' | 'IntraCommunitySupply' | 'Export';
export type DocumentLanguage = 'de' | 'en';

// Audit
export type AuditLog = Schemas['AuditLogResponse'];
export type AuditEntry = Schemas['AuditEntryResponse'];
export type AuditChange = Schemas['AuditChangeResponse'];
export type AuditEntityType = 'Customer' | 'Product' | 'Invoice' | 'Company';

// The API sends these as strings; the values are fixed by the backend's check constraints.
export type CustomerKind = 'Company' | 'Person';

/** The `status` filter every list endpoint accepts. */
export type StatusFilter = 'active' | 'archived' | 'all';
export type CustomerStatusFilter = StatusFilter;
