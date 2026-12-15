import { Injectable, signal } from '@angular/core';

export interface GeoLocationCoordinates {
  latitude: number;
  longitude: number;
  accuracy: number;
  timestamp: number;
}

@Injectable({
  providedIn: 'root',
})
export class GeoLocationService {
  readonly currentCoordinates = signal<GeoLocationCoordinates | null>(null);
  readonly locationPermission = signal<'granted' | 'denied' | 'prompt' | 'unsupported'>('prompt');
  readonly isLocating = signal<boolean>(false);

  constructor() {
    this.initLocation();
  }

  /**
   * Initializes browser geolocation detection.
   * Prompts user once; if accepted, stores coordinates for document access verification.
   * If denied or unavailable, gracefully falls back to IP-based verification without blocking UI.
   */
  initLocation(): void {
    if (typeof window === 'undefined' || !navigator.geolocation) {
      this.locationPermission.set('unsupported');
      return;
    }

    // Check cached location from session storage if fresh (< 15 mins old)
    try {
      const cached = sessionStorage.getItem('mcl_client_geo');
      if (cached) {
        const parsed: GeoLocationCoordinates = JSON.parse(cached);
        if (Date.now() - parsed.timestamp < 15 * 60 * 1000) {
          this.currentCoordinates.set(parsed);
          this.locationPermission.set('granted');
          return;
        }
      }
    } catch {
      // Ignore session storage errors
    }

    this.requestCurrentPosition();
  }

  requestCurrentPosition(): Promise<GeoLocationCoordinates | null> {
    return new Promise((resolve) => {
      if (!navigator.geolocation) {
        this.locationPermission.set('unsupported');
        resolve(null);
        return;
      }

      this.isLocating.set(true);

      navigator.geolocation.getCurrentPosition(
        (pos) => {
          this.isLocating.set(false);
          this.locationPermission.set('granted');
          const coords: GeoLocationCoordinates = {
            latitude: parseFloat(pos.coords.latitude.toFixed(6)),
            longitude: parseFloat(pos.coords.longitude.toFixed(6)),
            accuracy: Math.round(pos.coords.accuracy),
            timestamp: Date.now(),
          };
          this.currentCoordinates.set(coords);
          try {
            sessionStorage.setItem('mcl_client_geo', JSON.stringify(coords));
          } catch {
            // Ignore storage quota
          }
          resolve(coords);
        },
        (error) => {
          this.isLocating.set(false);
          if (error.code === error.PERMISSION_DENIED) {
            this.locationPermission.set('denied');
          }
          resolve(null);
        },
        {
          enableHighAccuracy: false, // Low power / fast response
          timeout: 8000,
          maximumAge: 10 * 60 * 1000,
        }
      );
    });
  }

  /**
   * Returns standard HTTP headers containing verified coordinates to attach to API requests.
   */
  getGeoHeaders(): Record<string, string> {
    const coords = this.currentCoordinates();
    if (!coords) return {};

    return {
      'X-Client-Geo-Lat': coords.latitude.toString(),
      'X-Client-Geo-Long': coords.longitude.toString(),
      'X-Client-Geo-Accuracy': coords.accuracy.toString(),
    };
  }
}

