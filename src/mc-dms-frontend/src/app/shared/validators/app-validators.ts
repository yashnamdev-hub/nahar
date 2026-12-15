import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { VALIDATION_LIMITS, VALIDATION_PATTERNS } from '../constants/validation.constants';

/**
 * Reusable Angular Validators for Reactive and Template-driven forms.
 * All core validation logic is contained here to avoid duplicating rules.
 */
export class AppValidators {
  /**
   * Rejects values containing only whitespace (e.g. "   ").
   * Empty string or null is considered valid (use Validators.required for mandatory fields).
   */
  static noWhitespace(): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (control.value === null || control.value === undefined) {
        return null;
      }
      const isString = typeof control.value === 'string';
      if (isString && control.value.length > 0 && control.value.trim().length === 0) {
        return { whitespace: true };
      }
      return null;
    };
  }

  /**
   * Enforces that the field is mandatory AND cannot be solely whitespace.
   */
  static requiredNoWhitespace(): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (control.value === null || control.value === undefined) {
        return { required: true };
      }
      const val = String(control.value);
      if (val.trim().length === 0) {
        return { required: true, whitespace: true };
      }
      return null;
    };
  }

  /**
   * Strictly rejects any whitespace character within the value (internal, leading, or trailing).
   * Ideal for fields like username, email, phone, OTP.
   * Rejects invalid spaces instead of silently stripping them.
   */
  static noSpaces(): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) {
        return null;
      }
      const val = String(control.value);
      if (/\s/.test(val)) {
        return { containsSpace: true };
      }
      return null;
    };
  }

  /**
   * Practical, maintainable email validator.
   * - Rejects any spaces
   * - Rejects malformed or incomplete domains (requires user@domain.tld with TLD >= 2)
   * - Enforces max length (default 30 per project specification)
   */
  static email(maxLength: number = VALIDATION_LIMITS.EMAIL.MAX): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) {
        return null;
      }
      const val = String(control.value);

      if (/\s/.test(val)) {
        return { containsSpace: true, email: true };
      }

      if (val.length > maxLength) {
        return {
          maxlength: { requiredLength: maxLength, actualLength: val.length },
          email: true,
        };
      }

      if (!VALIDATION_PATTERNS.EMAIL.test(val)) {
        return { email: true };
      }

      return null;
    };
  }

  /**
   * Username validation:
   * - No spaces allowed
   * - Min length (default 3) and Max length (default 30)
   * - Alphanumeric, dot, underscore, hyphen
   */
  static username(
    minLength: number = VALIDATION_LIMITS.USERNAME.MIN,
    maxLength: number = VALIDATION_LIMITS.USERNAME.MAX
  ): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) {
        return null;
      }
      const val = String(control.value);

      if (/\s/.test(val)) {
        return { containsSpace: true };
      }

      if (val.length < minLength) {
        return { minlength: { requiredLength: minLength, actualLength: val.length } };
      }

      if (val.length > maxLength) {
        return { maxlength: { requiredLength: maxLength, actualLength: val.length } };
      }

      if (!VALIDATION_PATTERNS.USERNAME.test(val)) {
        return { invalidUsername: true };
      }

      return null;
    };
  }

  /**
   * Full Name validation:
   * - Allows legitimate internal spaces (e.g. "John Doe")
   * - Rejects whitespace-only
   * - Min length (default 2) and Max length (default 50)
   */
  static fullName(
    minLength: number = VALIDATION_LIMITS.FULL_NAME.MIN,
    maxLength: number = VALIDATION_LIMITS.FULL_NAME.MAX
  ): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) {
        return null;
      }
      const val = String(control.value);

      if (val.length > 0 && val.trim().length === 0) {
        return { whitespace: true };
      }

      const trimmed = val.trim();
      if (trimmed.length < minLength) {
        return { minlength: { requiredLength: minLength, actualLength: trimmed.length } };
      }

      if (val.length > maxLength) {
        return { maxlength: { requiredLength: maxLength, actualLength: val.length } };
      }

      return null;
    };
  }

  /**
   * Phone number validation:
   * - No spaces allowed
   * - 10-digit standard Indian format
   */
  static phone(length: number = VALIDATION_LIMITS.PHONE.LENGTH): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) {
        return null;
      }
      const val = String(control.value);

      if (/\s/.test(val)) {
        return { containsSpace: true };
      }

      if (val.length > length) {
        return { maxlength: { requiredLength: length, actualLength: val.length } };
      }

      if (!VALIDATION_PATTERNS.PHONE.test(val)) {
        return { invalidPhone: true };
      }

      return null;
    };
  }

  /**
   * Max length validator using centralized limit.
   */
  static maxLength(max: number): ValidatorFn {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) {
        return null;
      }
      const val = String(control.value);
      if (val.length > max) {
        return { maxlength: { requiredLength: max, actualLength: val.length } };
      }
      return null;
    };
  }
}
