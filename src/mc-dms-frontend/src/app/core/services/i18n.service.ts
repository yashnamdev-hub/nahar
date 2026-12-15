import { Injectable, signal, computed } from '@angular/core';
import { TranslateService } from '@ngx-translate/core';
import { environment } from '../../../environments/environment';

const LANGUAGE_KEY = 'dms_language';

export type SupportedLanguage = 'en' | 'pa' | 'hi' | 'ur';

export interface LanguageOption {
  code: SupportedLanguage;
  label: string;
  nativeLabel: string;
  dir: 'ltr' | 'rtl';
  shortBadge: string;
  subText: string;
}

export const LANGUAGE_OPTIONS: readonly LanguageOption[] = [
  {
    code: 'en',
    label: 'English',
    nativeLabel: 'English',
    dir: 'ltr',
    shortBadge: 'EN',
    subText: 'Default UI',
  },
  {
    code: 'pa',
    label: 'Punjabi',
    nativeLabel: 'ਪੰਜਾਬੀ (ਗੁਰਮੁਖੀ)',
    dir: 'ltr',
    shortBadge: 'ਪੰ',
    subText: 'ਰਾਜ ਭਾਸ਼ਾ',
  },
  {
    code: 'hi',
    label: 'Hindi',
    nativeLabel: 'हिन्दी',
    dir: 'ltr',
    shortBadge: 'हि',
    subText: 'राजभाषा',
  },
  {
    code: 'ur',
    label: 'Urdu',
    nativeLabel: 'اُردُو',
    dir: 'rtl',
    shortBadge: 'اردو',
    subText: 'تاریخی ریونیو ریکارڈ',
  },
];

@Injectable({ providedIn: 'root' })
export class I18nService {
  private readonly currentLang = signal<SupportedLanguage>(this.loadStoredLanguage());

  /** Public readonly signal for the current language code */
  readonly language = this.currentLang.asReadonly();

  /** Public readonly signal for current language metadata */
  readonly currentOption = computed<LanguageOption>(() => {
    const code = this.currentLang();
    return LANGUAGE_OPTIONS.find((opt) => opt.code === code) || LANGUAGE_OPTIONS[0];
  });

  /** All supported languages */
  readonly availableLanguages = LANGUAGE_OPTIONS;

  constructor(private readonly translateService: TranslateService) {
    this.initializeLanguage();
  }

  /**
   * Switch the active language without page reload.
   * Updates ngx-translate, signal state, localStorage, and html lang/dir attributes.
   */
  switchLanguage(lang: SupportedLanguage): void {
    if (!environment.supportedLanguages.includes(lang)) {
      return;
    }

    this.translateService.use(lang);
    this.currentLang.set(lang);
    try {
      localStorage.setItem(LANGUAGE_KEY, lang);
    } catch {}

    this.applyDocumentDirection(lang);
  }

  /**
   * Get an instant translation for a key.
   * Falls back to the key itself if no translation is found.
   */
  translate(key: string, params?: Record<string, string>): string {
    return this.translateService.instant(key, params);
  }

  /**
   * Set language from user profile preference (called after login).
   */
  setLanguageFromPreference(lang: SupportedLanguage): void {
    this.switchLanguage(lang);
  }

  /**
   * Get the current language value (useful for non-signal contexts).
   */
  getCurrentLanguage(): SupportedLanguage {
    return this.currentLang();
  }

  private initializeLanguage(): void {
    const storedLang = this.loadStoredLanguage();
    this.translateService.setDefaultLang(environment.defaultLanguage);
    this.translateService.use(storedLang);
    this.applyDocumentDirection(storedLang);
  }

  private applyDocumentDirection(lang: SupportedLanguage): void {
    if (typeof document === 'undefined') return;

    document.documentElement.lang = lang;
    // Keep page layout strictly LTR across all languages so sidebar and navbar stay permanently fixed on the left
    document.documentElement.dir = 'ltr';
    document.documentElement.classList.remove('rtl-mode');
  }

  private loadStoredLanguage(): SupportedLanguage {
    if (typeof localStorage === 'undefined') {
      return environment.defaultLanguage as SupportedLanguage;
    }

    const stored = localStorage.getItem(LANGUAGE_KEY);
    if (stored && environment.supportedLanguages.includes(stored)) {
      return stored as SupportedLanguage;
    }
    return environment.defaultLanguage as SupportedLanguage;
  }
}

