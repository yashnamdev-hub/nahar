export { NoWhitespaceDirective } from './no-whitespace.directive';
export { DisallowSpacesDirective } from './disallow-spaces.directive';
export { TrimOnBlurDirective } from './trim-on-blur.directive';
export { EmailValidatorDirective } from './email-validator.directive';

import { NoWhitespaceDirective } from './no-whitespace.directive';
import { DisallowSpacesDirective } from './disallow-spaces.directive';
import { TrimOnBlurDirective } from './trim-on-blur.directive';
import { EmailValidatorDirective } from './email-validator.directive';

export const VALIDATION_DIRECTIVES = [
  NoWhitespaceDirective,
  DisallowSpacesDirective,
  TrimOnBlurDirective,
  EmailValidatorDirective,
] as const;
