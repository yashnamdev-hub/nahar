import { Component, OnInit, OnDestroy, HostListener, signal, input, ChangeDetectionStrategy } from '@angular/core';


export interface A11yState {
  fontSizeLevel: number; // -1, 0, 1, 2
  textSpacing: boolean;
  lineHeight: boolean;
  dyslexiaFriendly: boolean;
  adhdMode: boolean;
  saturation: 'normal' | 'high' | 'grayscale';
  darkMode: boolean;
  invertColors: boolean;
  highlightLinks: boolean;
  textToSpeech: boolean;
  bigCursor: boolean;
  pauseAnimations: boolean;
  hideImages: boolean;
}

const STORAGE_KEY = 'mc_dms_a11y_settings';

const DEFAULT_STATE: A11yState = {
  fontSizeLevel: 0,
  textSpacing: false,
  lineHeight: false,
  dyslexiaFriendly: false,
  adhdMode: false,
  saturation: 'normal',
  darkMode: false,
  invertColors: false,
  highlightLinks: false,
  textToSpeech: false,
  bigCursor: false,
  pauseAnimations: false,
  hideImages: false,
};

@Component({
  selector: 'app-accessibility-widget',
  standalone: true,
  imports: [],
  templateUrl: './accessibility-widget.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './accessibility-widget.component.scss',
})
export class AccessibilityWidgetComponent implements OnInit, OnDestroy {
  readonly showTrigger = input<boolean>(true);
  readonly isOpen = signal(false);
  readonly state = signal<A11yState>({ ...DEFAULT_STATE });
  readonly mousePosY = signal(0);

  private speechSynth: SpeechSynthesis | null = null;
  private hoverSpeechHandler: ((e: MouseEvent) => void) | null = null;

  ngOnInit(): void {
    if (typeof window !== 'undefined') {
      this.speechSynth = window.speechSynthesis || null;
      this.loadSavedState();
    }
  }

  ngOnDestroy(): void {
    this.disableTextToSpeech();
  }

  @HostListener('window:keydown', ['$event'])
  handleKeyDown(event: KeyboardEvent): void {
    if (event.ctrlKey && event.key === 'F2') {
      event.preventDefault();
      this.toggleOpen();
    } else if (event.key === 'Escape' && this.isOpen()) {
      this.isOpen.set(false);
    }
  }

  @HostListener('window:mousemove', ['$event'])
  handleMouseMove(event: MouseEvent): void {
    if (this.state().adhdMode) {
      this.mousePosY.set(event.clientY);
    }
  }

  toggleOpen(): void {
    this.isOpen.update((v) => !v);
  }

  // Feature Toggles
  adjustFontSize(delta: number): void {
    const current = this.state().fontSizeLevel;
    const next = Math.max(-1, Math.min(2, current + delta));
    this.updateState({ fontSizeLevel: next });
  }

  toggleOption(key: keyof A11yState): void {
    const currentVal = this.state()[key];
    if (typeof currentVal === 'boolean') {
      this.updateState({ [key]: !currentVal } as Partial<A11yState>);
    }
  }

  cycleSaturation(): void {
    const current = this.state().saturation;
    const modes: Array<'normal' | 'high' | 'grayscale'> = ['normal', 'high', 'grayscale'];
    const nextIdx = (modes.indexOf(current) + 1) % modes.length;
    this.updateState({ saturation: modes[nextIdx] });
  }

  resetAll(): void {
    this.updateState({ ...DEFAULT_STATE });
    if (this.speechSynth) {
      this.speechSynth.cancel();
    }
  }

  private updateState(partial: Partial<A11yState>): void {
    const newState = { ...this.state(), ...partial };
    this.state.set(newState);
    this.saveState(newState);
    this.applyClassesToDOM(newState);
  }

  private saveState(state: A11yState): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(state));
    } catch {
      // Storage restricted
    }
  }

  private loadSavedState(): void {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (raw) {
        const parsed = JSON.parse(raw);
        const merged = { ...DEFAULT_STATE, ...parsed };
        this.state.set(merged);
        this.applyClassesToDOM(merged);
      }
    } catch {
      // Ignore parse error
    }
  }

  private applyClassesToDOM(st: A11yState): void {
    const body = document.body;
    const root = document.documentElement;

    // Font size
    root.classList.remove('a11y-font-sm', 'a11y-font-lg-1', 'a11y-font-lg-2');
    if (st.fontSizeLevel === -1) root.classList.add('a11y-font-sm');
    if (st.fontSizeLevel === 1) root.classList.add('a11y-font-lg-1');
    if (st.fontSizeLevel === 2) root.classList.add('a11y-font-lg-2');

    // Text Spacing & Line Height
    body.classList.toggle('a11y-text-spacing', st.textSpacing);
    body.classList.toggle('a11y-line-height', st.lineHeight);

    // Dyslexia & ADHD
    body.classList.toggle('a11y-dyslexia', st.dyslexiaFriendly);

    // Color modes
    body.classList.toggle('a11y-dark-mode', st.darkMode);
    body.classList.toggle('a11y-invert', st.invertColors);

    // Saturation
    body.classList.remove('a11y-high-saturation', 'a11y-grayscale');
    if (st.saturation === 'high') body.classList.add('a11y-high-saturation');
    if (st.saturation === 'grayscale') body.classList.add('a11y-grayscale');

    // UI helpers
    body.classList.toggle('a11y-highlight-links', st.highlightLinks);
    body.classList.toggle('a11y-big-cursor', st.bigCursor);
    body.classList.toggle('a11y-pause-animations', st.pauseAnimations);
    body.classList.toggle('a11y-hide-images', st.hideImages);

    // Text to Speech
    if (st.textToSpeech) {
      this.enableTextToSpeech();
    } else {
      this.disableTextToSpeech();
    }
  }

  private enableTextToSpeech(): void {
    if (!this.speechSynth || this.hoverSpeechHandler) return;

    this.hoverSpeechHandler = (e: MouseEvent) => {
      const target = e.target as HTMLElement;
      if (!target) return;

      const text = target.ariaLabel || target.innerText || target.title;
      if (text && text.trim().length > 0 && text.trim().length < 200) {
        this.speechSynth?.cancel();
        const utterance = new SpeechSynthesisUtterance(text.trim());
        utterance.rate = 1.0;
        this.speechSynth?.speak(utterance);
      }
    };

    document.addEventListener('mouseover', this.hoverSpeechHandler);
  }

  private disableTextToSpeech(): void {
    if (this.hoverSpeechHandler) {
      document.removeEventListener('mouseover', this.hoverSpeechHandler);
      this.hoverSpeechHandler = null;
    }
    if (this.speechSynth) {
      this.speechSynth.cancel();
    }
  }
}
