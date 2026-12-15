import { Component, signal, computed, OnInit, ChangeDetectionStrategy, output } from '@angular/core';
import { RouterModule } from '@angular/router';
import { TranslateModule } from '@ngx-translate/core';
import { AuthService } from '../../../services/auth.service';
import { MenuPermissionItem, MenuPermissionService } from '../../../services/menu-permission.service';
import { UserGuideService } from '../../../services/user-guide.service';

@Component({
  selector: 'app-sidebar',
  standalone: true,
  imports: [RouterModule, TranslateModule],
  templateUrl: './sidebar.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './sidebar.component.scss',
})
export class SidebarComponent implements OnInit {
  readonly collapsed = signal(false);
  readonly collapseToggled = output<boolean>();

  readonly currentUser = this.authService.currentUser;

  readonly visibleMenuItems = computed<MenuPermissionItem[]>(() => {
    const canCreate = this.authService.canCreateDocument();
    return this.menuService.sidebarMenus().filter((item) => {
      if (item.requiresCreationRight && !canCreate) {
        return false;
      }
      return true;
    });
  });

  constructor(
    private readonly authService: AuthService,
    private readonly menuService: MenuPermissionService,
    private readonly guideService: UserGuideService
  ) {}

  ngOnInit(): void {
    this.menuService.ensureMenusLoaded().subscribe();
  }

  openManual(): void {
    this.guideService.openManual();
  }

  toggleCollapse(): void {
    this.collapsed.update((v) => !v);
    this.collapseToggled.emit(this.collapsed());
  }

  logout(): void {
    this.authService.logout();
  }
}
