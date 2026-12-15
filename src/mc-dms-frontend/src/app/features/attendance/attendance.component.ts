import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { StatsCardComponent } from '../../shared/components';
import { AttendanceService } from './attendance.service';
import { AttendanceRecord, PresentTodayStats } from './attendance.model';

export interface PageChangeEvent {
  page: number;
  pageSize: number;
}

@Component({
  selector: 'app-attendance',
  standalone: true,
  imports: [CommonModule, FormsModule, StatsCardComponent, DatePipe],
  templateUrl: './attendance.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./attendance.component.scss'],
})
export class AttendanceComponent implements OnInit {
  records = signal<AttendanceRecord[]>([]);
  loading = signal(true);
  totalRecords = signal(0);
  currentPage = signal(1);
  pageSize = signal(10);
  selectedDate = signal(this.formatDate(new Date()));
  presentToday = signal<PresentTodayStats | null>(null);

  totalPages = computed(() => Math.ceil(this.totalRecords() / this.pageSize()) || 1);

  constructor(private readonly attendanceService: AttendanceService) {}

  ngOnInit(): void {
    this.loadData();
    this.loadPresentToday();
  }

  onDateChange(date: string): void {
    this.selectedDate.set(date);
    this.currentPage.set(1);
    this.loadData();
  }

  onPageChange(event: PageChangeEvent): void {
    this.currentPage.set(event.page);
    this.pageSize.set(event.pageSize);
    this.loadData();
  }

  private loadData(): void {
    this.loading.set(true);
    this.attendanceService
      .getAttendanceRecords(this.currentPage(), this.pageSize(), this.selectedDate())
      .subscribe({
        next: (result) => {
          this.records.set(result.items);
          this.totalRecords.set(result.totalCount);
          this.loading.set(false);
        },
        error: () => {
          this.loading.set(false);
        },
      });
  }

  private loadPresentToday(): void {
    this.attendanceService.getPresentToday().subscribe({
      next: (stats) => {
        this.presentToday.set(stats);
      },
    });
  }

  private formatDate(date: Date): string {
    const year = date.getFullYear();
    const month = String(date.getMonth() + 1).padStart(2, '0');
    const day = String(date.getDate()).padStart(2, '0');
    return `${year}-${month}-${day}`;
  }
}
