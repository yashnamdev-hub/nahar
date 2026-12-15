import { Component, Input, ChangeDetectionStrategy } from '@angular/core';

import { DomSanitizer, SafeHtml } from '@angular/platform-browser';

/** SVG icon map — lightweight inline icons, no external library needed */
const SVG_ICONS: Record<string, string> = {
  'docs': `<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/><line x1="16" y1="13" x2="8" y2="13"/><line x1="16" y1="17" x2="8" y2="17"/><polyline points="10 9 9 9 8 9"/></svg>`,
  'pages': `<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect width="13" height="13" x="8" y="8" rx="2" ry="2"/><path d="M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2"/></svg>`,
  'storage': `<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><ellipse cx="12" cy="5" rx="9" ry="3"/><path d="M21 12c0 1.66-4 3-9 3s-9-1.34-9-3"/><path d="M3 5v14c0 1.66 4 3 9 3s9-1.34 9-3V5"/></svg>`,
  'active': `<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 11.08V12a10 10 0 1 1-5.93-9.14"/><polyline points="22 4 12 14.01 9 11.01"/></svg>`,
  'deed': `<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="3" width="18" height="18" rx="2" ry="2"/><line x1="8" y1="12" x2="16" y2="12"/><line x1="8" y1="8" x2="16" y2="8"/><line x1="8" y1="16" x2="12" y2="16"/></svg>`,
  'category': `<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 19a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5l2 3h9a2 2 0 0 1 2 2z"/></svg>`,
  'attendance': `<svg xmlns="http://www.w3.org/2000/svg" width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M23 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/></svg>`,
};

@Component({
  selector: 'app-stats-card',
  standalone: true,
  imports: [],
  template: `
    <div class="stats-card" [title]="label + (value !== undefined && value !== null ? ': ' + value : '')">
      <div class="stats-content">
        <span class="stats-label">{{ label }}</span>
        <div class="stats-value-row">
          <span class="stats-value" [class.is-text]="isText">{{ value }}</span>
          @if (badge) {
            <span class="stats-badge-pill" [class]="'badge-' + badgeType">{{ badge }}</span>
          }
        </div>
        @if (subtitle) {
          <span class="stats-subtitle">{{ subtitle }}</span>
        }
      </div>
      <div class="stats-icon" [style.background-color]="iconBg">
        <span class="stats-icon-svg" [innerHTML]="svgIcon"></span>
      </div>
    </div>
    `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    :host {
      display: block;
      min-height: 0;
      min-width: 0;
      width: 100%;
    }

    .stats-card {
      display: flex;
      align-items: center;
      justify-content: space-between;
      background-color: vars.$bg-card;
      border-radius: vars.$radius-lg;
      padding: 16px 14px;
      height: 100%;            /* fill grid cell — all cards same height */
      min-height: 100px;
      min-width: 0;
      box-sizing: border-box;
      box-shadow: vars.$shadow-sm;
      border: 1px solid vars.$border-light;
      transition: box-shadow 0.2s ease;
      overflow: hidden;

      &:hover {
        box-shadow: vars.$shadow-md;
      }
    }

    .stats-content {
      display: flex;
      flex-direction: column;
      gap: 3px;
      min-width: 0;
      flex: 1;
      overflow: hidden;
    }

    .stats-label {
      font-size: 11px;
      font-weight: 600;
      color: vars.$text-secondary;
      text-transform: uppercase;
      letter-spacing: 0.4px;
      line-height: 1.25;
      white-space: normal;
      word-break: break-word;
      overflow-wrap: break-word;
    }

    .stats-value-row {
      display: flex;
      align-items: baseline;
      gap: 6px;
      flex-wrap: wrap;
    }

    .stats-value {
      font-size: 26px;
      font-weight: 700;
      color: vars.$text-primary;
      line-height: 1.2;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;

      &.is-text {
        font-size: 16px;
        font-weight: 600;
        letter-spacing: -0.2px;
      }
    }

    .stats-badge-pill {
      font-size: 10.5px;
      font-weight: 700;
      padding: 1px 6.5px;
      border-radius: 9999px;
      line-height: 1.25;
      white-space: nowrap;

      &.badge-success {
        background: #dcfce7;
        color: #15803d;
      }
      &.badge-info {
        background: #eff6ff;
        color: #1d4ed8;
      }
      &.badge-warning {
        background: #fef3c7;
        color: #b45309;
      }
      &.badge-purple {
        background: #f3e8ff;
        color: #7e22ce;
      }
    }

    .stats-subtitle {
      font-size: 11px;
      font-weight: 500;
      color: #64748b;
      margin-top: 2px;
      line-height: 1.3;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }

    .stats-icon {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 42px;
      height: 42px;
      border-radius: vars.$radius-md;
      flex-shrink: 0;
      margin-left: 10px;
    }

    .stats-icon-svg {
      display: flex;
      align-items: center;
      justify-content: center;
      color: #fff;
      line-height: 0;
    }
  `],
})
export class StatsCardComponent {
  @Input({ required: true }) value!: string | number;
  @Input({ required: true }) label!: string;
  @Input() icon = 'docs';
  @Input() iconBg = '#3B82F6';
  @Input() subtitle = '';
  @Input() badge = '';
  @Input() badgeType: 'success' | 'info' | 'warning' | 'purple' = 'info';

  svgIcon: SafeHtml = '';

  get isText(): boolean {
    if (this.value === undefined || this.value === null) return false;
    const str = String(this.value).replace(/[%+]/g, '').trim();
    return isNaN(Number(str));
  }

  constructor(private sanitizer: DomSanitizer) {}

  ngOnChanges(): void {
    this.svgIcon = this.sanitizer.bypassSecurityTrustHtml(
      SVG_ICONS[this.icon] ?? SVG_ICONS['docs']
    );
  }

  ngOnInit(): void {
    this.svgIcon = this.sanitizer.bypassSecurityTrustHtml(
      SVG_ICONS[this.icon] ?? SVG_ICONS['docs']
    );
  }
}
