import { Component, computed, signal, OnInit, ChangeDetectionStrategy, HostListener } from '@angular/core';
import { RouterModule } from '@angular/router';

import { TranslateModule } from '@ngx-translate/core';
import { AuthService } from '../../../services/auth.service';
import { I18nService, SupportedLanguage } from '../../../services/i18n.service';
import { MenuPermissionService } from '../../../services/menu-permission.service';
import { UserGuideService } from '../../../services/user-guide.service';

@Component({
  selector: 'app-topbar',
  standalone: true,
  imports: [RouterModule, TranslateModule],
  templateUrl: './topbar.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './topbar.component.scss',
})
export class TopBarComponent implements OnInit {
  readonly currentUser = this.authService.currentUser;
  readonly currentLanguage = this.i18nService.language;
  readonly currentLangOption = this.i18nService.currentOption;
  readonly languages = this.i18nService.availableLanguages;
  readonly isLangMenuOpen = signal(false);
  readonly notificationCount = signal(0);

  readonly navbarMenus = computed(() => {
    const canCreate = this.authService.canCreateDocument();
    return this.menuService.navbarMenus().filter((item) => {
      if (item.requiresCreationRight && !canCreate) return false;
      return true;
    });
  });

  readonly userInitial = computed(() => {
    const user = this.currentUser();
    return user?.fullName ? user.fullName.charAt(0).toUpperCase() : '?';
  });

  constructor(
    private readonly authService: AuthService,
    private readonly i18nService: I18nService,
    private readonly menuService: MenuPermissionService,
    private readonly guideService: UserGuideService
  ) {}

  ngOnInit(): void {
    this.menuService.ensureMenusLoaded().subscribe();
  }

  openUserManual(): void {
    this.guideService.openManual();
  }

  toggleLangMenu(event?: Event): void {
    if (event) {
      event.stopPropagation();
    }
    this.isLangMenuOpen.update((v) => !v);
  }

  selectLanguage(lang: SupportedLanguage, event?: Event): void {
    if (event) {
      event.stopPropagation();
    }
    this.i18nService.switchLanguage(lang);
    this.isLangMenuOpen.set(false);
  }

  @HostListener('window:click')
  onWindowClick(): void {
    if (this.isLangMenuOpen()) {
      this.isLangMenuOpen.set(false);
    }
  }

  logout(): void {
    this.authService.logout();
  }
}

