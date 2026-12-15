import { Directive, forwardRef, Input } from '@angular/core';
import { AbstractControl, NG_VALIDATORS, ValidationErrors, Validator } from '@angular/forms';
import { AppValidators } from '../validators/app-validators';
import { VALIDATION_LIMITS } from '../constants/validation.constants';

/**
 * Reusable email validator directive.
 * Ensures consistent email validation in template-driven forms.
 *
 * Usage: <input [(ngModel)]="email" appEmail />
 * Or: <input [(ngModel)]="email" [appEmailMaxLength]="50" appEmail />
 */
@Directive({
  selector: '[appEmail]',
  standalone: true,
  providers: [
    {
      provide: NG_VALIDATORS,
      useExisting: forwardRef(() => EmailValidatorDirective),
      multi: true,
    },
  ],
})
export class EmailValidatorDirective implements Validator {
  @Input() appEmailMaxLength: number = VALIDATION_LIMITS.EMAIL.MAX;

  validate(control: AbstractControl): ValidationErrors | null {
    return AppValidators.email(this.appEmailMaxLength)(control);
  }
}
