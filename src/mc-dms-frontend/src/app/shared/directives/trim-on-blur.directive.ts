import { Directive, HostListener, Optional, Self } from '@angular/core';
import { NgControl } from '@angular/forms';

/**
 * UI behavior directive that trims leading and trailing whitespace on blur.
 * Crucially preserves internal spaces so names like "John Doe" are preserved,
 * but accidental leading/trailing spaces (e.g. " John Doe ") are trimmed.
 *
 * Usage: <input [(ngModel)]="fullName" appTrimOnBlur />
 */
@Directive({
  selector: '[appTrimOnBlur]',
  standalone: true,
})
export class TrimOnBlurDirective {
  constructor(@Optional() @Self() private readonly ngControl: NgControl) {}

  @HostListener('blur')
  onBlur(): void {
    if (this.ngControl?.control) {
      const val = this.ngControl.control.value;
      if (typeof val === 'string') {
        const trimmed = val.trim();
        if (trimmed !== val) {
          this.ngControl.control.setValue(trimmed);
          this.ngControl.control.markAsDirty();
        }
      }
    }
  }
}
