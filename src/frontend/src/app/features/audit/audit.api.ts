import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuditEntityType, AuditLog } from '../../core/api/api.types';

const API = '/api/v1/audit';

export interface AuditQuery {
  entityType?: AuditEntityType;
  entityId?: string;
  cursor?: string | null;
  limit?: number;
}

/** Who changed what, newest first. Owners and admins only (the API answers 403 to members). */
@Injectable({ providedIn: 'root' })
export class AuditApi {
  private readonly http = inject(HttpClient);

  list(query: AuditQuery = {}): Promise<AuditLog> {
    let params = new HttpParams();
    if (query.entityType) {
      params = params.set('entityType', query.entityType);
    }
    if (query.entityId) {
      params = params.set('entityId', query.entityId);
    }
    if (query.cursor) {
      params = params.set('cursor', query.cursor);
    }
    if (query.limit) {
      params = params.set('limit', query.limit);
    }
    return firstValueFrom(this.http.get<AuditLog>(API, { params }));
  }
}
