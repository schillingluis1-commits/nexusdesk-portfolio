import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  ContactRequest,
  CustomerDetail,
  CustomerPage,
  CustomerRequest,
  CustomerStatusFilter,
} from '../../core/api/api.types';

const API = '/api/v1/customers';

/** The version a change is based on, as an If-Match header: the server answers 412 if it is outdated. */
const ifMatch = (version: number) => ({ headers: { 'If-Match': `"${version}"` } });

export interface CustomerQuery {
  search?: string;
  status?: CustomerStatusFilter;
  cursor?: string | null;
  limit?: number;
}

/**
 * HTTP access to the CRM module. Every change sends the version the user saw and resolves to the
 * updated customer (with its new version), so pages never need to reload after saving.
 */
@Injectable({ providedIn: 'root' })
export class CustomersApi {
  private readonly http = inject(HttpClient);

  list(query: CustomerQuery): Promise<CustomerPage> {
    let params = new HttpParams();
    if (query.search?.trim()) params = params.set('search', query.search.trim());
    if (query.status) params = params.set('status', query.status);
    if (query.cursor) params = params.set('cursor', query.cursor);
    if (query.limit) params = params.set('limit', query.limit);
    return firstValueFrom(this.http.get<CustomerPage>(API, { params }));
  }

  get(id: string): Promise<CustomerDetail> {
    return firstValueFrom(this.http.get<CustomerDetail>(`${API}/${id}`));
  }

  create(request: CustomerRequest): Promise<CustomerDetail> {
    return firstValueFrom(this.http.post<CustomerDetail>(API, request));
  }

  update(id: string, version: number, request: CustomerRequest): Promise<CustomerDetail> {
    return firstValueFrom(this.http.put<CustomerDetail>(`${API}/${id}`, request, ifMatch(version)));
  }

  archive(customer: CustomerDetail): Promise<CustomerDetail> {
    return firstValueFrom(
      this.http.post<CustomerDetail>(`${API}/${customer.id}/archive`, {}, ifMatch(customer.version)),
    );
  }

  reactivate(customer: CustomerDetail): Promise<CustomerDetail> {
    return firstValueFrom(
      this.http.post<CustomerDetail>(`${API}/${customer.id}/reactivate`, {}, ifMatch(customer.version)),
    );
  }

  addContact(customer: CustomerDetail, request: ContactRequest): Promise<CustomerDetail> {
    return firstValueFrom(
      this.http.post<CustomerDetail>(`${API}/${customer.id}/contacts`, request, ifMatch(customer.version)),
    );
  }

  updateContact(customer: CustomerDetail, contactId: string, request: ContactRequest): Promise<CustomerDetail> {
    return firstValueFrom(
      this.http.put<CustomerDetail>(
        `${API}/${customer.id}/contacts/${contactId}`,
        request,
        ifMatch(customer.version),
      ),
    );
  }

  removeContact(customer: CustomerDetail, contactId: string): Promise<CustomerDetail> {
    return firstValueFrom(
      this.http.delete<CustomerDetail>(
        `${API}/${customer.id}/contacts/${contactId}`,
        ifMatch(customer.version),
      ),
    );
  }
}
