import { Component, Input, ChangeDetectionStrategy } from '@angular/core';


@Component({
  selector: 'app-category-badge',
  standalone: true,
  imports: [],
  template: `
    <span
      class="category-badge"
      [style.background-color]="backgroundColor"
      [style.color]="textColor"
      [title]="label">
      {{ label }}
    </span>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    .category-badge {
      display: inline-flex;
      align-items: center;
      padding: 3px 8px;
      border-radius: vars.$radius-sm;
      font-size: 11px;
      font-weight: 600;
      text-transform: uppercase;
      letter-spacing: 0.5px;
      white-space: nowrap;
      max-width: 100%;
      overflow: hidden;
      text-overflow: ellipsis;
      box-sizing: border-box;
    }
  `],
})
export class CategoryBadgeComponent {
  @Input({ required: true }) label!: string;
  @Input() backgroundColor = '#3B82F6';
  @Input() textColor = '#ffffff';
}
