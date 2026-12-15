import { Pipe, PipeTransform } from '@angular/core';
import { formatDate } from '@angular/common';

@Pipe({
  name: 'dateFormat',
  standalone: true,
})
export class DateFormatPipe implements PipeTransform {
  transform(
    value: string | number | Date | null | undefined,
    format = 'dd MMM yyyy, hh:mm a',
    locale = 'en-US'
  ): string {
    if (!value) {
      return '';
    }

    try {
      return formatDate(value, format, locale);
    } catch {
      return '';
    }
  }
}
