import {
  Component,
  signal,
  ChangeDetectionStrategy,
  OnInit,
  OnDestroy,
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

// ─── Fast Offline / Fallback Dictionary ──────────────────────────────────────
const FALLBACK_CACHE: Record<string, { en: string; hi: string; pa: string }> = {
  'yash namdev': { en: 'Yash Namdev', hi: 'यश नामदेव', pa: 'ਯਸ਼ ਨਾਮਦੇਵ' },
  'property mutation certificate': {
    en: 'Property Mutation Certificate',
    hi: 'संपत्ति परिवर्तन प्रमाणपत्र',
    pa: 'ਜਾਇਦਾਦ ਇੰਤਕਾਲ ਸਰਟੀਫਿਕੇਟ',
  },
  'ram kumar': { en: 'Ram Kumar', hi: 'राम कुमार', pa: 'ਰਾਮ ਕੁਮਾਰ' },
  'suresh sharma': { en: 'Suresh Sharma', hi: 'सुरेश शर्मा', pa: 'ਸੁਰੇਸ਼ ਸ਼ਰਮਾ' },
  'gurpreet singh': { en: 'Gurpreet Singh', hi: 'गुरप्रीत सिंह', pa: 'ਗੁਰਪ੍ਰੀਤ ਸਿੰਘ' },
  'harpreet kaur': { en: 'Harpreet Kaur', hi: 'हरप्रीत कौर', pa: 'ਹਰਪ੍ਰੀਤ ਕੌਰ' },
  'civil lines': { en: 'Civil Lines', hi: 'सिविल लाइन्स', pa: 'ਸਿਵਲ ਲਾਈਨਜ਼' },
  'model town': { en: 'Model Town', hi: 'मॉडल टाउन', pa: 'ਮਾਡਲ ਟਾਊਨ' },
  'ludhiana': { en: 'Ludhiana', hi: 'लुधियाना', pa: 'ਲੁਧਿਆਣਾ' },
  'municipal corporation': {
    en: 'Municipal Corporation',
    hi: 'नगर निगम',
    pa: 'ਨਗਰ ਨਿਗਮ',
  },
  'house tax receipt': { en: 'House Tax Receipt', hi: 'गृह कर रसीद', pa: 'ਘਰ ਟੈਕਸ ਰਸੀਦ' },
};

export type Lang = 'en' | 'hi' | 'pa';

export interface DemoField {
  id: string;
  label: { en: string; hi: string; pa: string };
  type: 'text' | 'textarea' | 'date' | 'number';
  isMultilingual: boolean;
  placeholder: { en: string; hi: string; pa: string };
  values: { en: string; hi: string; pa: string };
  isTranslating: boolean;
  isTranslated: boolean;
  confidence: number | null;
  lastSourceLang?: Lang;
}

function emptyVals(): { en: string; hi: string; pa: string } {
  return { en: '', hi: '', pa: '' };
}

@Component({
  selector: 'app-multilingual-demo',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './multilingual-demo.component.html',
  styleUrls: ['./multilingual-demo.component.scss'],
  changeDetection: ChangeDetectionStrategy.Default,
})
export class MultilingualDemoComponent implements OnInit, OnDestroy {
  activeLang = signal<Lang>('en');
  showBanner = signal(true);
  submitSuccess = signal(false);
  animatingSubmit = signal(false);
  isApiLive = signal(true);

  readonly langLabels: Record<Lang, string> = {
    en: 'English',
    hi: 'हिंदी',
    pa: 'ਪੰਜਾਬੀ',
  };

  readonly langFlags: Record<Lang, string> = {
    en: '🇬🇧',
    hi: '🇮🇳',
    pa: '🏴',
  };

  readonly langs: Lang[] = ['en', 'hi', 'pa'];

  fields: DemoField[] = [];
  private debounceTimers = new Map<string, any>();

  ngOnInit(): void {
    this.fields = this.buildFields();
  }

  ngOnDestroy(): void {
    this.debounceTimers.forEach((timer) => clearTimeout(timer));
    this.debounceTimers.clear();
  }

  private buildFields(): DemoField[] {
    return [
      {
        id: 'ownerName',
        label: { en: 'Owner / Applicant Name', hi: 'मालिक / आवेदक का नाम', pa: 'ਮਾਲਕ / ਬਿਨੈਕਾਰ ਦਾ ਨਾਮ' },
        type: 'text',
        isMultilingual: true,
        placeholder: {
          en: 'Type any name (e.g. Yash Namdev, Gurpreet Singh)...',
          hi: 'कोई भी नाम टाइप करें (जैसे यश नामदेव)...',
          pa: 'ਕੋਈ ਵੀ ਨਾਮ ਟਾਈਪ ਕਰੋ (ਜਿਵੇਂ ਯਸ਼ ਨਾਮਦੇਵ)...',
        },
        values: emptyVals(),
        isTranslating: false,
        isTranslated: false,
        confidence: null,
      },
      {
        id: 'docTitle',
        label: { en: 'Document Title', hi: 'दस्तावेज़ शीर्षक', pa: 'ਦਸਤਾਵੇਜ਼ ਸਿਰਲੇਖ' },
        type: 'text',
        isMultilingual: true,
        placeholder: {
          en: 'e.g. Property Mutation Certificate, Water Bill...',
          hi: 'जैसे संपत्ति परिवर्तन प्रमाणपत्र, पानी का बिल...',
          pa: 'ਜਿਵੇਂ ਜਾਇਦਾਦ ਇੰਤਕਾਲ ਸਰਟੀਫਿਕੇਟ, ਪਾਣੀ ਦਾ ਬਿੱਲ...',
        },
        values: emptyVals(),
        isTranslating: false,
        isTranslated: false,
        confidence: null,
      },
      {
        id: 'locality',
        label: { en: 'Locality / Area / Address', hi: 'क्षेत्र / मोहल्ला / पता', pa: 'ਇਲਾਕਾ / ਮੁਹੱਲਾ / ਪਤਾ' },
        type: 'text',
        isMultilingual: true,
        placeholder: {
          en: 'e.g. Civil Lines, Pakhowal Road, Ludhiana...',
          hi: 'जैसे सिविल लाइन्स, पखोवाल रोड, लुधियाना...',
          pa: 'ਜਿਵੇਂ ਸਿਵਲ ਲਾਈਨਜ਼, ਪੱਖੋਵਾਲ ਰੋਡ, ਲੁਧਿਆਣਾ...',
        },
        values: emptyVals(),
        isTranslating: false,
        isTranslated: false,
        confidence: null,
      },
      {
        id: 'remarks',
        label: { en: 'Remarks / Notes', hi: 'टिप्पणी / विवरण', pa: 'ਟਿੱਪਣੀ / ਵੇਰਵਾ' },
        type: 'textarea',
        isMultilingual: true,
        placeholder: {
          en: 'e.g. Verified by Zonal Office, pending final approval...',
          hi: 'जैसे जोनल कार्यालय द्वारा सत्यापित...',
          pa: 'ਜਿਵੇਂ ਜ਼ੋਨਲ ਦਫ਼ਤਰ ਵੱਲੋਂ ਤਸਦੀਕ ਕੀਤਾ ਗਿਆ...',
        },
        values: emptyVals(),
        isTranslating: false,
        isTranslated: false,
        confidence: null,
      },
      {
        id: 'khataNo',
        label: { en: 'Khata / File No.', hi: 'खाता / फ़ाइल नं.', pa: 'ਖਾਤਾ / ਫਾਇਲ ਨੰ.' },
        type: 'text',
        isMultilingual: false,
        placeholder: { en: 'e.g. MC-2024-00123', hi: 'e.g. MC-2024-00123', pa: 'e.g. MC-2024-00123' },
        values: emptyVals(),
        isTranslating: false,
        isTranslated: false,
        confidence: null,
      },
      {
        id: 'docDate',
        label: { en: 'Document Date', hi: 'दस्तावेज़ तारीख', pa: 'ਦਸਤਾਵੇਜ਼ ਮਿਤੀ' },
        type: 'date',
        isMultilingual: false,
        placeholder: { en: '', hi: '', pa: '' },
        values: emptyVals(),
        isTranslating: false,
        isTranslated: false,
        confidence: null,
      },
    ];
  }

  setLang(lang: Lang): void {
    this.activeLang.set(lang);
  }

  // ─── Free Google Translate API Engine (client=gtx) ──────────────────────────
  async translateWithGoogle(text: string, sl: Lang, tl: Lang): Promise<string> {
    const trimmed = text.trim();
    if (!trimmed) return '';

    try {
      const url = `https://translate.googleapis.com/translate_a/single?client=gtx&sl=${sl}&tl=${tl}&dt=t&q=${encodeURIComponent(trimmed)}`;
      const res = await fetch(url);
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const data = await res.json();

      if (Array.isArray(data) && Array.isArray(data[0])) {
        const translated = data[0].map((item: any) => item?.[0] || '').join('').trim();
        if (translated) {
          this.isApiLive.set(true);
          return translated;
        }
      }
    } catch (err) {
      console.warn(`[GoogleTranslate] Error translating "${trimmed}" from ${sl} to ${tl}:`, err);
    }

    // Fallback if offline
    return this.fallbackLookup(trimmed, sl, tl);
  }

  private fallbackLookup(text: string, sl: Lang, tl: Lang): string {
    const key = text.toLowerCase().trim();
    const entry = FALLBACK_CACHE[key];
    if (entry && entry[tl]) {
      return entry[tl];
    }
    return text;
  }

  // ─── Real-Time Trigger (Debounced while typing + Immediate on Blur) ──────────
  onFieldInput(field: DemoField, sourceLang: Lang = this.activeLang()): void {
    if (!field.isMultilingual) return;

    // Reset pending timer
    if (this.debounceTimers.has(field.id)) {
      clearTimeout(this.debounceTimers.get(field.id));
    }

    const val = field.values[sourceLang]?.trim();
    if (!val) {
      this.clearTranslations(field, sourceLang);
      return;
    }

    // Auto-translate 500ms after user pauses typing
    const timer = setTimeout(() => {
      this.executeTranslation(field, sourceLang);
      this.debounceTimers.delete(field.id);
    }, 500);

    this.debounceTimers.set(field.id, timer);
  }

  onFieldBlur(field: DemoField, sourceLang: Lang = this.activeLang()): void {
    if (!field.isMultilingual) return;

    if (this.debounceTimers.has(field.id)) {
      clearTimeout(this.debounceTimers.get(field.id));
      this.debounceTimers.delete(field.id);
    }

    this.executeTranslation(field, sourceLang);
  }

  async executeTranslation(field: DemoField, sourceLang: Lang): Promise<void> {
    const text = field.values[sourceLang]?.trim();
    if (!text) {
      this.clearTranslations(field, sourceLang);
      return;
    }

    field.isTranslating = true;
    field.lastSourceLang = sourceLang;
    const targetLangs = this.langs.filter((l) => l !== sourceLang);

    try {
      const results = await Promise.all(
        targetLangs.map((tl) => this.translateWithGoogle(text, sourceLang, tl))
      );

      targetLangs.forEach((tl, idx) => {
        const translatedVal = results[idx];
        if (translatedVal) {
          field.values[tl] = translatedVal;
        }
      });

      field.confidence = 98; // Google Translate high fidelity
      field.isTranslated = true;
    } catch (e) {
      console.error('Translation failed:', e);
      field.confidence = 65;
    } finally {
      field.isTranslating = false;
    }
  }

  private clearTranslations(field: DemoField, preserveLang: Lang): void {
    this.langs.forEach((l) => {
      if (l !== preserveLang) field.values[l] = '';
    });
    field.isTranslated = false;
    field.confidence = null;
    field.isTranslating = false;
  }

  clearField(field: DemoField): void {
    field.values = emptyVals();
    field.isTranslated = false;
    field.confidence = null;
    field.isTranslating = false;
  }

  // ─── OCR Auto-Fill Live Simulation ──────────────────────────────────────────
  async autoFillFromOcr(): Promise<void> {
    const samples = [
      { id: 'ownerName', en: 'Yash Namdev' },
      { id: 'docTitle', en: 'Property Mutation Certificate' },
      { id: 'locality', en: 'Civil Lines, Ludhiana' },
      { id: 'remarks', en: 'Verified under Nahar Developers Document Standards' },
      { id: 'khataNo', en: 'LDH-MUT-2026-0894' },
    ];

    for (let i = 0; i < samples.length; i++) {
      const item = samples[i];
      const field = this.fields.find((f) => f.id === item.id);
      if (!field) continue;

      if (!field.isMultilingual) {
        field.values.en = item.en;
        field.values.hi = item.en;
        field.values.pa = item.en;
        continue;
      }

      field.isTranslating = true;
      field.values.en = item.en;

      // Translate live with Google API
      const [hi, pa] = await Promise.all([
        this.translateWithGoogle(item.en, 'en', 'hi'),
        this.translateWithGoogle(item.en, 'en', 'pa'),
      ]);

      field.values.hi = hi;
      field.values.pa = pa;
      field.isTranslated = true;
      field.confidence = 99;
      field.isTranslating = false;

      // Slight stagger for realism
      await new Promise((r) => setTimeout(r, 200));
    }
  }

  resetForm(): void {
    this.fields = this.buildFields();
    this.submitSuccess.set(false);
  }

  handleSubmit(): void {
    this.animatingSubmit.set(true);
    setTimeout(() => {
      this.animatingSubmit.set(false);
      this.submitSuccess.set(true);
    }, 900);
  }

  get currentLang(): Lang {
    return this.activeLang();
  }

  hasAnyValue(): boolean {
    return this.fields.some((f) => !!f.values.en || !!f.values.hi || !!f.values.pa);
  }

  fieldLabel(field: DemoField): string {
    return field.label[this.currentLang] || field.label.en;
  }

  fieldPlaceholder(field: DemoField): string {
    return field.placeholder[this.currentLang] || field.placeholder.en;
  }

  otherLangs(field: DemoField): Lang[] {
    return this.langs.filter((l) => l !== this.currentLang);
  }

  hasTranslations(field: DemoField): boolean {
    if (!field.isMultilingual) return false;
    return this.otherLangs(field).some((l) => !!field.values[l]);
  }
}
