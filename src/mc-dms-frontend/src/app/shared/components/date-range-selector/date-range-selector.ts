import { Component, ElementRef, HostListener, computed, output, signal, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';

export interface DateRangeValue {
  startDate: string;
  endDate: string;
  label: string;
}

interface Preset {
  label: string;
  getRange: () => { start: Date; end: Date };
}
@Component({
  selector: 'app-date-range-selector',
  imports: [FormsModule],
  template: `<div class="date-range-selector">
    <button type="button" class="range-trigger" (click)="toggleOpen()">
      <span class="range-icon">📅</span>
      <span class="range-label">{{ displayLabel() }}</span>
      <span class="chevron" [class.open]="isOpen()">▾</span>
    </button>
  
    @if (isOpen()) {
      <div class="range-dropdown">
        <ul class="preset-list">
          @for (preset of presets; track preset) {
            <li>
              <button
                type="button"
                class="preset-btn"
                [class.active]="activeLabel() === preset.label"
                (click)="applyPreset(preset)">
                {{ preset.label }}
              </button>
            </li>
          }
          <li>
            <button
              type="button"
              class="preset-btn"
              [class.active]="activeLabel() === 'Custom'"
              (click)="selectCustom()">
              Custom Range
            </button>
          </li>
        </ul>
        @if (activeLabel() === 'Custom') {
          <div class="custom-range">
            <div class="custom-field">
              <label>From</label>
              <input type="date" [ngModel]="customStart()" (ngModelChange)="customStart.set($event)" [max]="customEnd()" />
            </div>
            <div class="custom-field">
              <label>To</label>
              <input type="date" [ngModel]="customEnd()" (ngModelChange)="customEnd.set($event)" [min]="customStart()" [max]="maxDate" />
            </div>
            <button type="button" class="apply-btn" (click)="applyCustomRange()">Apply</button>
          </div>
        }
      </div>
    }
  </div>`,
   styles: [`@use '../../../../styles/variables' as vars;

.date-range-selector {
  position: relative;
}

.range-trigger {
  display: flex;
  align-items: center;
  gap: vars.$spacing-xs;
  padding: 8px 14px;
  background-color: vars.$bg-card;
  border: 1px solid vars.$border-default;
  border-radius: vars.$radius-md;
  font-size: 13px;
  font-weight: 500;
  color: vars.$text-primary;
  cursor: pointer;
  transition: border-color 0.15s ease;

  &:hover {
    border-color: vars.$accent-blue;
  }
}

.chevron {
  font-size: 10px;
  color: vars.$text-muted;
  transition: transform 0.15s ease;

  &.open {
    transform: rotate(180deg);
  }
}

.range-dropdown {
  position: absolute;
  top: calc(100% + 8px);
  right: 0;
  z-index: 20;
  min-width: 220px;
  background-color: vars.$bg-card;
  border-radius: vars.$radius-lg;
  box-shadow: vars.$shadow-sm;
  border: 1px solid vars.$border-light;
  padding: vars.$spacing-sm;
}

.preset-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.preset-btn {
  width: 100%;
  text-align: left;
  padding: 8px 10px;
  border: none;
  background: none;
  border-radius: vars.$radius-md;
  font-size: 13px;
  color: vars.$text-primary;
  cursor: pointer;

  &:hover {
    background-color: vars.$bg-page;
  }

  &.active {
    background-color: vars.$accent-blue;
    color: #fff;
  }
}

.custom-range {
  margin-top: vars.$spacing-sm;
  padding-top: vars.$spacing-sm;
  border-top: 1px solid vars.$border-light;
  display: flex;
  flex-direction: column;
  gap: vars.$spacing-sm;
}

.custom-field {
  display: flex;
  flex-direction: column;
  gap: 4px;

  label {
    font-size: 11px;
    color: vars.$text-muted;
  }

  input[type='date'] {
    padding: 6px 8px;
    border: 1px solid vars.$border-default;
    border-radius: vars.$radius-md;
    font-size: 13px;
  }
}

.apply-btn {
  padding: 8px;
  background-color: vars.$accent-blue;
  color: #fff;
  border: none;
  border-radius: vars.$radius-md;
  font-size: 13px;
  font-weight: 600;
  cursor: pointer;

  &:hover {
    opacity: 0.9;
  }
}
  `],

  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DateRangeSelectorComponent {
  rangeChange = output<DateRangeValue>();

  isOpen = signal(false);
  activeLabel = signal('Last 30 Days');
  customStart = signal(this.toInputDate(this.daysAgo(29)));
  customEnd = signal(this.toInputDate(new Date()));
  maxDate = this.toInputDate(new Date());

  readonly presets: Preset[] = [
    { label: 'Today', getRange: () => ({ start: new Date(), end: new Date() }) },
    { label: 'Last 7 Days', getRange: () => ({ start: this.daysAgo(6), end: new Date() }) },
    { label: 'Last 30 Days', getRange: () => ({ start: this.daysAgo(29), end: new Date() }) },
    { label: 'Last 3 Months', getRange: () => ({ start: this.daysAgo(89), end: new Date() }) },
    { label: 'This Year', getRange: () => ({ start: new Date(new Date().getFullYear(), 0, 1), end: new Date() }) },
  ];

  displayLabel = computed(() =>
    this.activeLabel() === 'Custom'
      ? `${this.formatShort(this.customStart())} – ${this.formatShort(this.customEnd())}`
      : this.activeLabel()
  );

  constructor(private readonly elementRef: ElementRef<HTMLElement>) {
    // Emit the default range once, so the dashboard's first load goes through the same path
    queueMicrotask(() => this.applyPreset(this.presets[2]));
  }

  toggleOpen(): void {
    this.isOpen.update((v) => !v);
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (!this.elementRef.nativeElement.contains(event.target as Node)) {
      this.isOpen.set(false);
    }
  }

  applyPreset(preset: Preset): void {
    const { start, end } = preset.getRange();
    this.activeLabel.set(preset.label);
    this.customStart.set(this.toInputDate(start));
    this.customEnd.set(this.toInputDate(end));
    this.emitRange(start, end);
    this.isOpen.set(false);
  }

  selectCustom(): void {
    this.activeLabel.set('Custom');
  }

  applyCustomRange(): void {
    const start = new Date(this.customStart());
    const end = new Date(this.customEnd());
    if (start > end) return;
    this.emitRange(start, end);
    this.isOpen.set(false);
  }

  private emitRange(start: Date, end: Date): void {
    this.rangeChange.emit({
      startDate: this.toInputDate(start),
      endDate: this.toInputDate(end),
      label: this.activeLabel(),
    });
  }

  private daysAgo(days: number): Date {
    const d = new Date();
    d.setDate(d.getDate() - days);
    return d;
  }

  private toInputDate(d: Date): string {
    return d.toISOString().slice(0, 10);
  }

  private formatShort(dateStr: string): string {
    return new Date(dateStr).toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
  }
}