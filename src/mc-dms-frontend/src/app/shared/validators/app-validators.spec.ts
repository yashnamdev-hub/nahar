import { FormControl } from '@angular/forms';
import { AppValidators } from './app-validators';
import { VALIDATION_LIMITS } from '../constants/validation.constants';

describe('AppValidators', () => {
  describe('noWhitespace', () => {
    const validator = AppValidators.noWhitespace();

    it('should return null for empty string or null (defer to required validator)', () => {
      expect(validator(new FormControl(''))).toBeNull();
      expect(validator(new FormControl(null))).toBeNull();
    });

    it('should return error for whitespace-only strings', () => {
      expect(validator(new FormControl('   '))).toEqual({ whitespace: true });
      expect(validator(new FormControl(' \t \n '))).toEqual({ whitespace: true });
    });

    it('should return null for valid non-whitespace strings', () => {
      expect(validator(new FormControl('hello'))).toBeNull();
      expect(validator(new FormControl('  hello  '))).toBeNull();
    });
  });

  describe('requiredNoWhitespace', () => {
    const validator = AppValidators.requiredNoWhitespace();

    it('should return required error for empty string, null, or undefined', () => {
      expect(validator(new FormControl(''))).toEqual({ required: true, whitespace: true });
      expect(validator(new FormControl(null))).toEqual({ required: true });
    });

    it('should return whitespace error for pure whitespace', () => {
      expect(validator(new FormControl('   '))).toEqual({ required: true, whitespace: true });
    });

    it('should return null when valid text exists', () => {
      expect(validator(new FormControl('valid text'))).toBeNull();
    });
  });

  describe('noSpaces', () => {
    const validator = AppValidators.noSpaces();

    it('should return null for null, undefined, or empty string', () => {
      expect(validator(new FormControl(''))).toBeNull();
      expect(validator(new FormControl(null))).toBeNull();
    });

    it('should return error when spaces exist anywhere in the string', () => {
      expect(validator(new FormControl('john doe'))).toEqual({ containsSpace: true });
      expect(validator(new FormControl(' johndoe'))).toEqual({ containsSpace: true });
      expect(validator(new FormControl('johndoe '))).toEqual({ containsSpace: true });
    });

    it('should return null when there are no spaces', () => {
      expect(validator(new FormControl('johndoe'))).toBeNull();
      expect(validator(new FormControl('user.name_123'))).toBeNull();
    });
  });

  describe('email', () => {
    const validator = AppValidators.email();

    it('should return null for empty value', () => {
      expect(validator(new FormControl(''))).toBeNull();
    });

    it('should return error if email contains spaces', () => {
      expect(validator(new FormControl('test @example.com'))).toEqual({ containsSpace: true, email: true });
      expect(validator(new FormControl('test@ example.com'))).toEqual({ containsSpace: true, email: true });
    });

    it('should return error if email exceeds max length (30)', () => {
      const longEmail = 'a'.repeat(25) + '@test.com'; // 34 chars
      const result = validator(new FormControl(longEmail));
      expect(result).not.toBeNull();
      expect(result?.['email']).toBeTrue();
      expect(result?.['maxlength']?.requiredLength).toBe(VALIDATION_LIMITS.EMAIL.MAX);
    });

    it('should return error for malformed emails', () => {
      expect(validator(new FormControl('notanemail'))).toEqual({ email: true });
      expect(validator(new FormControl('user@'))).toEqual({ email: true });
      expect(validator(new FormControl('@domain.com'))).toEqual({ email: true });
      expect(validator(new FormControl('user@domain.'))).toEqual({ email: true });
      expect(validator(new FormControl('user@domain.c'))).toEqual({ email: true });
    });

    it('should return null for valid emails under limit', () => {
      expect(validator(new FormControl('admin@mcl.gov.in'))).toBeNull();
      expect(validator(new FormControl('john.doe@test.com'))).toBeNull();
    });
  });

  describe('username', () => {
    const validator = AppValidators.username();

    it('should return error if username contains spaces', () => {
      expect(validator(new FormControl('john doe'))).toEqual({ containsSpace: true });
    });

    it('should return error if username is shorter than min length (3)', () => {
      expect(validator(new FormControl('ab'))).toEqual({
        minlength: { requiredLength: 3, actualLength: 2 },
      });
    });

    it('should return error if username exceeds max length (30)', () => {
      const longUsername = 'a'.repeat(31);
      expect(validator(new FormControl(longUsername))).toEqual({
        maxlength: { requiredLength: 30, actualLength: 31 },
      });
    });

    it('should return error for invalid characters', () => {
      expect(validator(new FormControl('john@doe!'))).toEqual({ invalidUsername: true });
    });

    it('should return null for valid username', () => {
      expect(validator(new FormControl('john_doe.123'))).toBeNull();
    });
  });

  describe('fullName', () => {
    const validator = AppValidators.fullName();

    it('should return whitespace error for pure whitespace', () => {
      expect(validator(new FormControl('   '))).toEqual({ whitespace: true });
    });

    it('should allow legitimate internal spaces (e.g. John Doe)', () => {
      expect(validator(new FormControl('John Doe'))).toBeNull();
      expect(validator(new FormControl('Dr. Jane A. Smith'))).toBeNull();
    });

    it('should return error if trimmed length is less than 2', () => {
      expect(validator(new FormControl('A'))).toEqual({
        minlength: { requiredLength: 2, actualLength: 1 },
      });
    });

    it('should return error if length exceeds 50', () => {
      const longName = 'A'.repeat(51);
      expect(validator(new FormControl(longName))).toEqual({
        maxlength: { requiredLength: 50, actualLength: 51 },
      });
    });
  });

  describe('phone', () => {
    const validator = AppValidators.phone();

    it('should return error if phone contains spaces', () => {
      expect(validator(new FormControl('98765 43210'))).toEqual({ containsSpace: true });
    });

    it('should return error if phone is not 10 digits', () => {
      expect(validator(new FormControl('12345'))).toEqual({ invalidPhone: true });
    });

    it('should return error if phone does not start with 6-9', () => {
      expect(validator(new FormControl('1234567890'))).toEqual({ invalidPhone: true });
    });

    it('should return null for valid 10-digit Indian mobile number', () => {
      expect(validator(new FormControl('9876543210'))).toBeNull();
      expect(validator(new FormControl('8123456789'))).toBeNull();
    });
  });
});
