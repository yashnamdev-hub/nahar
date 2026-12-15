import { Directive, forwardRef } from '@angular/core';
import { AbstractControl, NG_VALIDATORS, ValidationErrors, Validator } from '@angular/forms';
import { AppValidators } from '../validators/app-validators';

/**
 * Validator directive that rejects inputs containing only whitespace.
 * Usage: <input [(ngModel)]="name" appNoWhitespace />
 */
@Directive({
  selector: '[appNoWhitespace]',
  standalone: true,
  providers: [
    {
      provide: NG_VALIDATORS,
      useExisting: forwardRef(() => NoWhitespaceDirective),
      multi: true,
    },
  ],
})
export class NoWhitespaceDirective implements Validator {
  private readonly validator = AppValidators.noWhitespace();

  validate(control: AbstractControl): ValidationErrors | null {
    return this.validator(control);
  }
}
