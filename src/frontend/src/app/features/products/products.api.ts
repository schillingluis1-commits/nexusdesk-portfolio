import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ProductDetail, ProductPage, ProductRequest, StatusFilter } from '../../core/api/api.types';

const API = '/api/v1/products';

/** The version a change is based on, as an If-Match header: the server answers 412 if it is outdated. */
const ifMatch = (version: number) => ({ headers: { 'If-Match': `"${version}"` } });

export interface ProductQuery {
  search?: string;
  status?: StatusFilter;
  cursor?: string | null;
  limit?: number;
}

/**
 * HTTP access to the Catalog module. Every change sends the version the user saw and resolves to the
 * updated product (with its new version), so pages never need to reload after saving.
 */
@Injectable({ providedIn: 'root' })
export class ProductsApi {
  private readonly http = inject(HttpClient);

  list(query: ProductQuery): Promise<ProductPage> {
    let params = new HttpParams();
    if (query.search?.trim()) params = params.set('search', query.search.trim());
    if (query.status) params = params.set('status', query.status);
    if (query.cursor) params = params.set('cursor', query.cursor);
    if (query.limit) params = params.set('limit', query.limit);
    return firstValueFrom(this.http.get<ProductPage>(API, { params }));
  }

  get(id: string): Promise<ProductDetail> {
    return firstValueFrom(this.http.get<ProductDetail>(`${API}/${id}`));
  }

  create(request: ProductRequest): Promise<ProductDetail> {
    return firstValueFrom(this.http.post<ProductDetail>(API, request));
  }

  update(id: string, version: number, request: ProductRequest): Promise<ProductDetail> {
    return firstValueFrom(this.http.put<ProductDetail>(`${API}/${id}`, request, ifMatch(version)));
  }

  archive(product: ProductDetail): Promise<ProductDetail> {
    return firstValueFrom(this.http.post<ProductDetail>(`${API}/${product.id}/archive`, {}, ifMatch(product.version)));
  }

  reactivate(product: ProductDetail): Promise<ProductDetail> {
    return firstValueFrom(
      this.http.post<ProductDetail>(`${API}/${product.id}/reactivate`, {}, ifMatch(product.version)),
    );
  }
}
