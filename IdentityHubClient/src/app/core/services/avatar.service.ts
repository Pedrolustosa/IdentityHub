import { HttpClient } from '@angular/common/http';
import { AppConfigService } from './app-config.service';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, shareReplay, throwError } from 'rxjs';
import { User } from '../models/auth.models';

@Injectable({ providedIn: 'root' })
export class AvatarService {
  private readonly http = inject(HttpClient);
  private readonly config = inject(AppConfigService);
  private get baseUrl() {
    return this.config.apiUrl('/api/users');
  }
  private readonly cache = new Map<string, Observable<Blob>>();

  get(userId: string, version: number | null): Observable<string> {
    const key = `${userId}:${version ?? 0}`;
    let blob$ = this.cache.get(key);

    if (!blob$) {
      blob$ = this.http
        .get(`${this.baseUrl}/${encodeURIComponent(userId)}/avatar`, {
          params: { v: String(version ?? 0) },
          responseType: 'blob',
        })
        .pipe(
          catchError((error) => {
            this.cache.delete(key);
            return throwError(() => error);
          }),
          shareReplay({ bufferSize: 1, refCount: false }),
        );
      this.cache.set(key, blob$);
    }

    return blob$.pipe(map((blob) => URL.createObjectURL(blob)));
  }

  upload(image: Blob): Observable<User> {
    const body = new FormData();
    body.append('file', image, image.type === 'image/webp' ? 'avatar.webp' : 'avatar.jpg');
    return this.http.put<User>(`${this.baseUrl}/me/avatar`, body);
  }

  remove(): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/me/avatar`);
  }

  invalidate(userId: string): void {
    for (const key of [...this.cache.keys()]) {
      if (key.startsWith(`${userId}:`)) {
        this.cache.delete(key);
      }
    }
  }
}
