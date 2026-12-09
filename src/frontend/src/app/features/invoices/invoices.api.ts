import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  Invoice,
  InvoiceDraftRequest,
  InvoiceLineRequest,
  InvoicePage,
  InvoiceStatusFilter,
  PaymentRequest,
} from '../../core/api/api.types';

const API = '/api/v1/invoices';

/** Blob → text via FileReader (Blob.text() is missing in some test environments). */
function readText(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as string);
    reader.onerror = () => reject(reader.error);
    reader.readAsText(blob);
  });
}

/** The version a change is based on, as an If-Match header: the server answers 412 if it is outdated. */
const ifMatch = (invoice: Invoice) => ({ headers: { 'If-Match': `"${invoice.version}"` } });

export interface InvoiceQuery {
  search?: string;
  status?: InvoiceStatusFilter;
  cursor?: string | null;
  limit?: number;
}

/**
 * HTTP access to the Billing module. Every change sends the version on screen and resolves to the updated
 * invoice (new version, recalculated totals), so pages never need to reload after a change.
 */
@Injectable({ providedIn: 'root' })
export class InvoicesApi {
  private readonly http = inject(HttpClient);

  list(query: InvoiceQuery): Promise<InvoicePage> {
    let params = new HttpParams();
    if (query.search?.trim()) params = params.set('search', query.search.trim());
    if (query.status && query.status !== 'all') params = params.set('status', query.status);
    if (query.cursor) params = params.set('cursor', query.cursor);
    if (query.limit) params = params.set('limit', query.limit);
    return firstValueFrom(this.http.get<InvoicePage>(API, { params }));
  }

  get(id: string): Promise<Invoice> {
    return firstValueFrom(this.http.get<Invoice>(`${API}/${id}`));
  }

  createDraft(customerId: string): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(API, { customerId }));
  }

  updateDraft(invoice: Invoice, request: InvoiceDraftRequest): Promise<Invoice> {
    return firstValueFrom(this.http.put<Invoice>(`${API}/${invoice.id}`, request, ifMatch(invoice)));
  }

  deleteDraft(invoice: Invoice): Promise<void> {
    return firstValueFrom(this.http.delete<void>(`${API}/${invoice.id}`, ifMatch(invoice)));
  }

  addLine(invoice: Invoice, request: InvoiceLineRequest): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(`${API}/${invoice.id}/lines`, request, ifMatch(invoice)));
  }

  updateLine(invoice: Invoice, lineId: string, request: InvoiceLineRequest): Promise<Invoice> {
    return firstValueFrom(this.http.put<Invoice>(`${API}/${invoice.id}/lines/${lineId}`, request, ifMatch(invoice)));
  }

  removeLine(invoice: Invoice, lineId: string): Promise<Invoice> {
    return firstValueFrom(this.http.delete<Invoice>(`${API}/${invoice.id}/lines/${lineId}`, ifMatch(invoice)));
  }

  issue(invoice: Invoice): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(`${API}/${invoice.id}/issue`, {}, ifMatch(invoice)));
  }

  recordPayment(invoice: Invoice, request: PaymentRequest): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(`${API}/${invoice.id}/payments`, request, ifMatch(invoice)));
  }

  cancel(invoice: Invoice): Promise<Invoice> {
    return firstValueFrom(this.http.post<Invoice>(`${API}/${invoice.id}/cancel`, {}, ifMatch(invoice)));
  }

  /** The PDF (ZUGFeRD for issued invoices, a preview for drafts); with download the browser saves it. */
  pdfUrl(id: string, download = false): string {
    return `${API}/${id}/pdf${download ? '?download=true' : ''}`;
  }

  /**
   * Fetches the XRechnung XML. Errors (e.g. 409 "details missing") arrive as a Blob, so they are turned back into
   * JSON problems here and problemMessage() works as usual.
   */
  async xrechnung(invoice: Invoice): Promise<{ blob: Blob; fileName: string }> {
    try {
      const blob = await firstValueFrom(this.http.get(`${API}/${invoice.id}/xrechnung`, { responseType: 'blob' }));
      return { blob, fileName: `${invoice.number}.xml` };
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.error instanceof Blob) {
        let problem: unknown = null;
        try {
          problem = JSON.parse(await readText(error.error));
        } catch {
          // not JSON: keep the original error body out of the message
        }
        throw new HttpErrorResponse({ status: error.status, statusText: error.statusText, url: error.url ?? undefined, error: problem });
      }
      throw error;
    }
  }
}
