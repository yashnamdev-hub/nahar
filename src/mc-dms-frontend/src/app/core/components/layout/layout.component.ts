import {
  Component,
  OnInit,
  signal,
  ChangeDetectionStrategy,
  inject,
  HostListener,
  viewChild,
  ElementRef,
} from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { SidebarComponent } from './sidebar/sidebar.component';
import { TopBarComponent } from './topbar/topbar.component';
import { AccessibilityWidgetComponent } from '../../../shared/components/accessibility-widget/accessibility-widget.component';
import { UserManualModalComponent, GuidedTourOverlayComponent } from '../../../shared/components/user-manual';
import { UserGuideService } from '../../services/user-guide.service';

@Component({
  selector: 'app-layout',
  standalone: true,
  imports: [
    RouterOutlet,
    SidebarComponent,
    TopBarComponent,
    AccessibilityWidgetComponent,
    UserManualModalComponent,
    GuidedTourOverlayComponent,
  ],
  templateUrl: './layout.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './layout.component.scss',
})
export class LayoutComponent implements OnInit {
  private readonly guideService = inject(UserGuideService);
  readonly sidebarCollapsed = signal(false);

  // Widget dock signals
  readonly a11yWidget = viewChild(AccessibilityWidgetComponent);
  readonly dockContainer = viewChild<ElementRef<HTMLElement>>('dockContainer');

  readonly dockCollapsed = signal<boolean>(false);
  readonly isDragging = signal<boolean>(false);
  readonly dockX = signal<number>(0);
  readonly dockY = signal<number>(0);

  private startPointerX = 0;
  private startPointerY = 0;
  private startDockX = 0;
  private startDockY = 0;
  private hasMoved = false;

  ngOnInit(): void {
    if (typeof window !== 'undefined') {
      try {
        const savedCollapsed = localStorage.getItem('mc_dms_dock_collapsed');
        if (savedCollapsed === 'true') {
          this.dockCollapsed.set(true);
        }
      } catch {}

      this.initDockPosition();
    }
  }

  private initDockPosition(): void {
    if (typeof window === 'undefined') return;

    try {
      const savedPos = localStorage.getItem('mc_dms_dock_pos');
      if (savedPos) {
        const parsed = JSON.parse(savedPos);
        if (typeof parsed?.x === 'number' && typeof parsed?.y === 'number') {
          this.dockX.set(parsed.x);
          this.dockY.set(parsed.y);
          setTimeout(() => this.clampPosition(), 60);
          return;
        }
      }
    } catch {}

    // Default position: bottom-right with safe margins
    const isCollapsed = this.dockCollapsed();
    const approxWidth = isCollapsed ? 64 : 360;
    const defaultX = Math.max(16, window.innerWidth - approxWidth - 24);
    const defaultY = Math.max(16, window.innerHeight - 64);
    this.dockX.set(defaultX);
    this.dockY.set(defaultY);
  }

  @HostListener('window:resize')
  onWindowResize(): void {
    this.clampPosition();
  }

  @HostListener('window:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    // Alt + H toggles hide/show (minimize/expand) of the quick dock
    if (event.altKey && (event.key === 'h' || event.key === 'H')) {
      event.preventDefault();
      this.toggleCollapse();
    }
  }

  onSidebarToggled(collapsed: boolean): void {
    this.sidebarCollapsed.set(collapsed);
  }

  openManual(): void {
    if (this.isDragging()) return;
    this.guideService.openManual();
  }

  openAccessibility(): void {
    if (this.isDragging()) return;
    this.a11yWidget()?.toggleOpen();
  }

  toggleCollapse(event?: Event): void {
    if (event) {
      event.stopPropagation();
    }
    if (this.isDragging()) return;

    const nextState = !this.dockCollapsed();
    this.dockCollapsed.set(nextState);

    try {
      localStorage.setItem('mc_dms_dock_collapsed', String(nextState));
    } catch {}

    // Clamp coordinates after DOM update so expanding doesn't overflow right/bottom
    setTimeout(() => {
      this.clampPosition();
    }, 30);
  }

  onPointerDown(event: PointerEvent): void {
    // Only primary mouse button or touch
    if (event.button !== 0) return;

    this.startPointerX = event.clientX;
    this.startPointerY = event.clientY;
    this.startDockX = this.dockX();
    this.startDockY = this.dockY();
    this.hasMoved = false;

    const onPointerMove = (e: PointerEvent) => {
      const dx = e.clientX - this.startPointerX;
      const dy = e.clientY - this.startPointerY;

      if (!this.hasMoved && Math.hypot(dx, dy) > 4) {
        this.hasMoved = true;
        this.isDragging.set(true);
      }

      if (this.hasMoved) {
        e.preventDefault();
        const el = this.dockContainer()?.nativeElement;
        const width = el?.offsetWidth || (this.dockCollapsed() ? 64 : 360);
        const height = el?.offsetHeight || 44;
        const pad = 10;

        const maxX = Math.max(pad, window.innerWidth - width - pad);
        const maxY = Math.max(pad, window.innerHeight - height - pad);

        const targetX = Math.min(Math.max(pad, this.startDockX + dx), maxX);
        const targetY = Math.min(Math.max(pad, this.startDockY + dy), maxY);

        this.dockX.set(targetX);
        this.dockY.set(targetY);
      }
    };

    const onPointerUp = () => {
      window.removeEventListener('pointermove', onPointerMove);
      window.removeEventListener('pointerup', onPointerUp);
      window.removeEventListener('pointercancel', onPointerUp);

      if (this.hasMoved) {
        try {
          localStorage.setItem(
            'mc_dms_dock_pos',
            JSON.stringify({ x: this.dockX(), y: this.dockY() })
          );
        } catch {}
        setTimeout(() => {
          this.isDragging.set(false);
        }, 100);
      } else {
        this.isDragging.set(false);
      }
    };

    window.addEventListener('pointermove', onPointerMove, { passive: false });
    window.addEventListener('pointerup', onPointerUp);
    window.addEventListener('pointercancel', onPointerUp);
  }

  private clampPosition(): void {
    if (typeof window === 'undefined') return;
    const el = this.dockContainer()?.nativeElement;
    const width = el?.offsetWidth || (this.dockCollapsed() ? 64 : 360);
    const height = el?.offsetHeight || 44;
    const pad = 10;

    const maxX = Math.max(pad, window.innerWidth - width - pad);
    const maxY = Math.max(pad, window.innerHeight - height - pad);

    const curX = this.dockX();
    const curY = this.dockY();

    const clampedX = Math.min(Math.max(pad, curX), maxX);
    const clampedY = Math.min(Math.max(pad, curY), maxY);

    if (clampedX !== curX || clampedY !== curY) {
      this.dockX.set(clampedX);
      this.dockY.set(clampedY);
      try {
        localStorage.setItem(
          'mc_dms_dock_pos',
          JSON.stringify({ x: clampedX, y: clampedY })
        );
      } catch {}
    }
  }
}

