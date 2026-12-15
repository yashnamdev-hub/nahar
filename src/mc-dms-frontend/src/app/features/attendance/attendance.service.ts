import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { PagedResult } from '../../core/models/api.model';
import { AttendanceRecord, PresentTodayStats } from './attendance.model';

@Injectable({ providedIn: 'root' })
export class AttendanceService {
  constructor(private readonly api: ApiService) {}

  getAttendanceRecords(
    page: number,
    pageSize: number,
    date: string
  ): Observable<PagedResult<AttendanceRecord>> {
    return this.api.get<PagedResult<AttendanceRecord>>('/api/v1/attendance', {
      page,
      pageSize,
      date,
    });
  }

  getPresentToday(): Observable<PresentTodayStats> {
    return this.api.get<PresentTodayStats>('/api/v1/attendance/present-today');
  }
}
