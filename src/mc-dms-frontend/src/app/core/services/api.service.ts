import { Injectable } from '@angular/core';
import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError, map } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { ApiError } from '../models';

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly baseUrl = environment.apiUrl;

  constructor(private readonly http: HttpClient) {}

  get<T>(path: string, params?: Record<string, string | number | boolean>): Observable<T> {
    let httpParams = new HttpParams();
    if (params) {
      Object.entries(params).forEach(([key, value]) => {
        if (value !== null && value !== undefined) {
          httpParams = httpParams.set(key, String(value));
        }
      });
    }
    return this.http
      .get<T>(`${this.baseUrl}${path}`, { params: httpParams })
      .pipe(catchError(this.handleError));
  }

  post<T>(path: string, body: unknown = {}): Observable<T> {
    return this.http
      .post<T>(`${this.baseUrl}${path}`, body)
      .pipe(catchError(this.handleError));
  }

  put<T>(path: string, body: unknown = {}): Observable<T> {
    return this.http
      .put<T>(`${this.baseUrl}${path}`, body)
      .pipe(catchError(this.handleError));
  }

  patch<T>(path: string, body: unknown = {}): Observable<T> {
    return this.http
      .patch<T>(`${this.baseUrl}${path}`, body)
      .pipe(catchError(this.handleError));
  }

  delete<T>(path: string, body?: unknown): Observable<T> {
    if (body) {
      return this.http
        .request<T>('DELETE', `${this.baseUrl}${path}`, { body })
        .pipe(catchError(this.handleError));
    }
    return this.http
      .delete<T>(`${this.baseUrl}${path}`)
      .pipe(catchError(this.handleError));
  }

  postFormData<T>(path: string, formData: FormData): Observable<T> {
    return this.http
      .post<T>(`${this.baseUrl}${path}`, formData)
      .pipe(catchError(this.handleError));
  }

  getBlob(path: string, params?: Record<string, string | number | boolean>): Observable<Blob> {
    let httpParams = new HttpParams();
    if (params) {
      Object.entries(params).forEach(([key, value]) => {
        if (value !== null && value !== undefined) {
          httpParams = httpParams.set(key, String(value));
        }
      });
    }
    return this.http
      .get(`${this.baseUrl}${path}`, { params: httpParams, responseType: 'blob', observe: 'response' })
      .pipe(
        catchError(this.handleBlobError.bind(this)),
        map((response: any) => response.body as Blob)
      );
  }

  postBlob(path: string, body: unknown = {}): Observable<Blob> {
    return this.http
      .post(`${this.baseUrl}${path}`, body, { responseType: 'blob', observe: 'response' })
      .pipe(
        catchError(this.handleBlobError.bind(this)),
        map((response: any) => response.body as Blob)
      );
  }

  private handleBlobError(error: HttpErrorResponse): Observable<never> {
    // When responseType is 'blob', Angular wraps the error body as a Blob too.
    // We need to read it as text to extract the real JSON error message.
    if (error.error instanceof Blob) {
      return new Observable((subscriber) => {
        const reader = new FileReader();
        reader.onload = () => {
          try {
            const json = JSON.parse(reader.result as string);
            const apiError: ApiError = {
              type: json.type || 'https://mc-ludhiana-dms.gov.in/errors/unknown',
              title: json.title || 'Request failed',
              status: error.status || 500,
              detail: json.detail || json.message || error.message || 'Unknown error',
              instance: json.instance || '',
              traceId: json.traceId || '',
            };
            subscriber.error(apiError);
          } catch {
            subscriber.error({
              type: 'https://mc-ludhiana-dms.gov.in/errors/unknown',
              title: `HTTP ${error.status}`,
              status: error.status || 500,
              detail: error.statusText || 'File request failed',
              instance: '',
              traceId: '',
            } as ApiError);
          }
        };
        reader.onerror = () => subscriber.error(error);
        reader.readAsText(error.error);
      });
    }
    return this.handleError(error);
  }

  private handleError(error: HttpErrorResponse): Observable<never> {
    let apiError: ApiError;

    if (error.error && typeof error.error === 'object' && 'title' in error.error) {
      apiError = error.error as ApiError;
    } else {
      apiError = {
        type: 'https://mc-ludhiana-dms.gov.in/errors/unknown',
        title: 'An unexpected error occurred',
        status: error.status || 500,
        detail: error.message || 'Unknown error',
        instance: '',
        traceId: '',
      };
    }

    return throwError(() => apiError);
  }
}
