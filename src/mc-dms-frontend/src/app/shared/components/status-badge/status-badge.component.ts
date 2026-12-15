import { Component, Input, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';

export type DocumentStatus = 'Active' | 'Pending' | 'Archived' | 'Rejected' | 'Reverted';

@Component({
  selector: 'app-status-badge',
  standalone: true,
  imports: [CommonModule],
  template: `
    <span class="status-badge" [ngClass]="'status-' + (status | lowercase)">
      {{ status === 'Rejected' ? 'Reverted' : status }}
    </span>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    .status-badge {
      display: inline-flex;
      align-items: center;
      padding: 4px 12px;
      border-radius: vars.$radius-full;
      font-size: 12px;
      font-weight: 600;
      text-transform: capitalize;
      white-space: nowrap;
    }

    .status-active {
      background-color: vars.$status-active-bg;
      color: vars.$status-active;
    }

    .status-pending {
      background-color: vars.$status-pending-bg;
      color: vars.$status-pending;
    }

    .status-archived {
      background-color: vars.$status-archived-bg;
      color: vars.$status-archived;
    }

    .status-rejected,
    .status-reverted {
      background-color: vars.$status-rejected-bg;
      color: vars.$status-rejected;
    }
  `],
})
export class StatusBadgeComponent {
  @Input({ required: true }) status!: DocumentStatus;
}
