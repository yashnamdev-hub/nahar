import {
  Component,
  inject,
  signal,
  computed,
  effect,
  HostListener,
  ChangeDetectionStrategy,
  PLATFORM_ID,
} from '@angular/core';
import { isPlatformBrowser, CommonModule } from '@angular/common';
import { UserGuideService, TourStep } from '../../../core/services/user-guide.service';

interface SpotlightRect {
  top: number;
  left: number;
  width: number;
  height: number;
  visible: boolean;
}

@Component({
  selector: 'app-guided-tour-overlay',
  standalone: true,
  imports: [CommonModule],
  templateUrl: './guided-tour-overlay.component.html',
  styleUrl: './guided-tour-overlay.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GuidedTourOverlayComponent {
  readonly guideService = inject(UserGuideService);
  private readonly platformId = inject(PLATFORM_ID);

  readonly spotlight = signal<SpotlightRect>({
    top: 0,
    left: 0,
    width: 0,
    height: 0,
    visible: false,
  });

  readonly cardPosition = signal<{ top: number; left: number; placement: string }>({
    top: 100,
    left: 100,
    placement: 'bottom',
  });

  readonly isVisible = computed(() => this.guideService.isTourActive());
  readonly currentStep = computed(() => this.guideService.currentStep());
  readonly currentStepIndex = computed(() => this.guideService.currentStepIndex());
  readonly totalSteps = computed(() => this.guideService.totalSteps());
  readonly isLastStep = computed(() => this.currentStepIndex() === this.totalSteps() - 1);
  readonly isSpeaking = computed(() => this.guideService.isSpeaking());
  readonly lang = computed(() => this.guideService.language());
  readonly isHindi = computed(() => this.lang() === 'hi');

  constructor() {
    effect(() => {
      const active = this.guideService.isTourActive();
      const step = this.guideService.currentStep();
      if (active && step) {
        // Allow DOM to settle after possible route change
        setTimeout(() => this.recalculatePositions(), 250);
      }
    });
  }

  @HostListener('window:resize')
  @HostListener('window:scroll')
  onWindowChange(): void {
    if (this.isVisible()) {
      this.recalculatePositions();
    }
  }

  @HostListener('window:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    if (!this.isVisible()) return;

    if (event.key === 'Escape') {
      this.guideService.exitTour();
    } else if (event.key === 'ArrowRight' || event.key === 'Enter') {
      this.guideService.nextStep();
    } else if (event.key === 'ArrowLeft') {
      this.guideService.prevStep();
    }
  }

  toggleLanguage(): void {
    this.guideService.toggleLanguage();
    if (this.isSpeaking()) {
      this.guideService.narrateCurrentStep();
    }
  }

  toggleVoice(): void {
    this.guideService.narrateCurrentStep();
  }

  recalculatePositions(): void {
    if (!isPlatformBrowser(this.platformId)) return;

    const step = this.currentStep();
    if (!step) {
      this.spotlight.set({ top: 0, left: 0, width: 0, height: 0, visible: false });
      return;
    }

    const targetEl = document.querySelector(step.targetSelector) as HTMLElement | null;
    if (!targetEl) {
      const viewW = window.innerWidth;
      const viewH = window.innerHeight;
      this.spotlight.set({
        top: viewH / 2 - 40,
        left: viewW / 2 - 40,
        width: 80,
        height: 80,
        visible: false,
      });
      this.cardPosition.set({
        top: Math.max(80, viewH / 2 - 140),
        left: Math.max(20, viewW / 2 - 200),
        placement: 'center',
      });
      return;
    }

    targetEl.scrollIntoView({ behavior: 'smooth', block: 'nearest' });

    const rect = targetEl.getBoundingClientRect();
    const padding = 8;
    const sTop = Math.max(0, rect.top - padding);
    const sLeft = Math.max(0, rect.left - padding);
    const sWidth = rect.width + padding * 2;
    const sHeight = rect.height + padding * 2;

    this.spotlight.set({
      top: sTop,
      left: sLeft,
      width: sWidth,
      height: sHeight,
      visible: true,
    });

    // Compute Card Placement
    const cardW = 400;
    const cardH = 240;
    const margin = 16;
    let cardTop = sTop;
    let cardLeft = sLeft;
    let placement = step.placement;

    switch (placement) {
      case 'right':
        cardLeft = sLeft + sWidth + margin;
        cardTop = sTop + (sHeight / 2) - (cardH / 2);
        if (cardLeft + cardW > window.innerWidth) {
          cardLeft = Math.max(16, sLeft - cardW - margin);
          placement = 'left';
        }
        break;

      case 'left':
        cardLeft = sLeft - cardW - margin;
        cardTop = sTop + (sHeight / 2) - (cardH / 2);
        if (cardLeft < 16) {
          cardLeft = sLeft + sWidth + margin;
          placement = 'right';
        }
        break;

      case 'top':
        cardTop = sTop - cardH - margin;
        cardLeft = sLeft + (sWidth / 2) - (cardW / 2);
        if (cardTop < 16) {
          cardTop = sTop + sHeight + margin;
          placement = 'bottom';
        }
        break;

      case 'bottom':
      default:
        cardTop = sTop + sHeight + margin;
        cardLeft = sLeft + (sWidth / 2) - (cardW / 2);
        if (cardTop + cardH > window.innerHeight) {
          cardTop = Math.max(16, sTop - cardH - margin);
          placement = 'top';
        }
        break;
    }

    cardLeft = Math.min(Math.max(16, cardLeft), window.innerWidth - cardW - 24);
    cardTop = Math.min(Math.max(16, cardTop), window.innerHeight - cardH - 24);

    this.cardPosition.set({
      top: cardTop,
      left: cardLeft,
      placement,
    });
  }

  next(): void {
    this.guideService.nextStep();
  }

  prev(): void {
    this.guideService.prevStep();
  }

  skip(): void {
    this.guideService.exitTour();
  }
}
