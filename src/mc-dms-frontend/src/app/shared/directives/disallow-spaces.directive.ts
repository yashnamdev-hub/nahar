import { Directive, forwardRef, HostListener, Input } from '@angular/core';
import { AbstractControl, NG_VALIDATORS, ValidationErrors, Validator } from '@angular/forms';
import { AppValidators } from '../validators/app-validators';

/**
 * UI behavior and validator directive that strictly disallows spaces.
 * - Prevents the Space key from being typed.
 * - Intercepts paste events and rejects/removes spaces.
 * - Enforces validation error { containsSpace: true } if spaces exist.
 *
 * Usage: <input [(ngModel)]="username" appDisallowSpaces />
 * Or dynamic: <input [appDisallowSpaces]="isNoSpaceField" />
 */
@Directive({
  selector: '[appDisallowSpaces]',
  standalone: true,
  providers: [
    {
      provide: NG_VALIDATORS,
      useExisting: forwardRef(() => DisallowSpacesDirective),
      multi: true,
    },
  ],
})
export class DisallowSpacesDirective implements Validator {
  @Input() appDisallowSpaces: boolean | string = true;

  private readonly validator = AppValidators.noSpaces();

  private isEnabled(): boolean {
    return this.appDisallowSpaces !== false && this.appDisallowSpaces !== 'false';
  }

  @HostListener('keydown', ['$event'])
  onKeyDown(event: KeyboardEvent): void {
    if (!this.isEnabled()) return;
    if (event.key === ' ' || event.code === 'Space') {
      event.preventDefault();
    }
  }

  @HostListener('paste', ['$event'])
  onPaste(event: ClipboardEvent): void {
    if (!this.isEnabled()) return;
    const pastedData = event.clipboardData?.getData('text');
    if (pastedData && /\s/.test(pastedData)) {
      event.preventDefault();
      // Remove spaces from pasted text and insert cleanly
      const sanitized = pastedData.replace(/\s+/g, '');
      const input = event.target as HTMLInputElement;
      if (input) {
        const start = input.selectionStart ?? input.value.length;
        const end = input.selectionEnd ?? input.value.length;
        const currentVal = input.value;
        const nextVal = currentVal.substring(0, start) + sanitized + currentVal.substring(end);
        input.value = nextVal;
        input.dispatchEvent(new Event('input', { bubbles: true }));
        input.dispatchEvent(new Event('change', { bubbles: true }));
      }
    }
  }

  validate(control: AbstractControl): ValidationErrors | null {
    if (!this.isEnabled()) return null;
    return this.validator(control);
  }
}

