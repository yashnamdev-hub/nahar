import {
  Component,
  inject,
  signal,
  computed,
  ChangeDetectionStrategy,
  HostListener,
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { UserGuideService, GuideRole, GuideLang } from '../../../core/services/user-guide.service';

@Component({
  selector: 'app-user-manual-modal',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './user-manual-modal.component.html',
  styleUrl: './user-manual-modal.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UserManualModalComponent {
  readonly guideService = inject(UserGuideService);
  private readonly router = inject(Router);

  readonly isOpen = computed(() => this.guideService.isManualOpen());
  readonly activeTab = computed(() => this.guideService.activeTab());
  readonly lang = computed(() => this.guideService.language());
  readonly isHindi = computed(() => this.lang() === 'hi');
  readonly isSpeaking = computed(() => this.guideService.isSpeaking());
  readonly isFullscreen = signal<boolean>(false);
  readonly searchText = signal<string>('');

  @HostListener('window:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    if (!this.isOpen()) {
      if (event.key === 'F1' || (event.key === '?' && !this.isTypingInInput(event))) {
        event.preventDefault();
        this.guideService.openManual();
      }
      return;
    }

    if (event.key === 'Escape') {
      this.close();
    }
  }

  private isTypingInInput(event: KeyboardEvent): boolean {
    const target = event.target as HTMLElement;
    return target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.isContentEditable;
  }

  setTab(tab: GuideRole): void {
    this.guideService.setTab(tab);
  }

  toggleLanguage(): void {
    this.guideService.toggleLanguage();
  }

  setLanguage(lang: GuideLang): void {
    this.guideService.setLanguage(lang);
  }

  toggleSpeech(textToRead: string): void {
    if (this.isSpeaking()) {
      this.guideService.stopSpeech();
    } else {
      this.guideService.speak(textToRead, this.lang());
    }
  }

  toggleFullscreen(): void {
    this.isFullscreen.update((f) => !f);
  }

  close(): void {
    this.guideService.closeManual();
  }

  startLiveTour(role?: 'maker' | 'checker' | 'supervisor'): void {
    this.guideService.startTour(role);
  }

  navigateTo(route: string): void {
    this.close();
    this.router.navigateByUrl(route);
  }

  onSearchChange(text: string): void {
    this.searchText.set(text.toLowerCase());
  }
}
