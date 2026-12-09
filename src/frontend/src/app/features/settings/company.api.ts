import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Company, CompanyRequest } from '../../core/api/api.types';

const API = '/api/v1/tenant/company';

/** The organization's company details (printed on invoices). */
@Injectable({ providedIn: 'root' })
export class CompanyApi {
  private readonly http = inject(HttpClient);

  get(): Promise<Company> {
    return firstValueFrom(this.http.get<Company>(API));
  }

  /** Owners and admins only; based on the version that was loaded (412 if someone else saved first). */
  update(version: number, request: CompanyRequest): Promise<Company> {
    return firstValueFrom(this.http.put<Company>(API, request, { headers: { 'If-Match': `"${version}"` } }));
  }
}
