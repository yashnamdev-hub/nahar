/**
 * Centralized Validation Limits and Patterns.
 * Ensures consistent validation across Angular forms and templates.
 */
export const VALIDATION_LIMITS = {
  USERNAME: {
    MIN: 3,
    MAX: 30,
  },
  FULL_NAME: {
    MIN: 2,
    MAX: 50,
  },
  EMAIL: {
    MAX: 30,
  },
  PHONE: {
    LENGTH: 10,
    MAX: 10,
  },
  WHATSAPP: {
    LENGTH: 10,
    MAX: 10,
  },
  PASSWORD: {
    MIN: 8,
    MAX: 50,
  },
  SEARCH: {
    MAX: 100,
  },
  NAME: {
    MAX: 50,
  },
  DESCRIPTION: {
    MAX: 500,
  },
  OTP: {
    LENGTH: 6,
  },
} as const;

export const VALIDATION_PATTERNS = {
  /**
   * Practical, maintainable email regex:
   * Requires non-whitespace user part, @, domain part, and >= 2 char TLD.
   * Disallows spaces.
   */
  EMAIL: /^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$/,

  /**
   * Username: alphanumeric, dot, underscore, hyphen. No spaces allowed.
   */
  USERNAME: /^[a-zA-Z0-9._-]+$/,

  /**
   * 10-digit Indian phone number starting with 6-9.
   */
  PHONE: /^[6-9]\d{9}$/,

  /**
   * 6-digit numeric OTP.
   */
  OTP: /^\d{6}$/,
} as const;
