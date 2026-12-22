import { Component, OnInit, OnDestroy, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Dialog } from '@angular/cdk/dialog';
import { forkJoin } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { AlertService } from '../../core/services/alert.service';
import { MenuPermissionService } from '../../core/services/menu-permission.service';
import { UserRole } from '../../core/models/user.model';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../shared/components';
import {
  SettingsService,
  ZoneDetail,
  Ward,
  SegregationPreview,
  SegregationStatus,
} from './settings.service';
import { WardFormDialogComponent, WardFormDialogData, WardFormResult } from './ward-form-dialog.component';
import { ZoneFormDialogComponent, ZoneFormDialogData, ZoneFormResult } from './zone-form-dialog.component';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './settings.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./settings.component.scss'],
})
export class SettingsComponent implements OnInit, OnDestroy {
  zones = signal<ZoneDetail[]>([]);
  wards = signal<Ward[]>([]);
  selectedZoneId = signal<number | null>(null);
  searchQuery = signal('');
  loading = signal(true);
  saving = signal(false);

  // Storage Folder Segregation state (Super Admin only)
  segregationPreview = signal<SegregationPreview | null>(null);
  segregationStatus = signal<SegregationStatus | null>(null);
  loadingSegregation = signal(false);
  startingSegregation = signal(false);
  showSampleMoves = signal(false);
  private pollTimer: ReturnType<typeof setInterval> | null = null;

  canManage = computed(() => {
    const perm = this.menuPermissionService.getPermission('settings');
    if (perm && (perm.canCreate || perm.canEdit || perm.canDelete)) {
      return true;
    }
    return (
      this.authService.hasMinimumLevel(4) ||
      this.authService.hasRole(UserRole.AgencyAdmin)
    );
  });

  isSuperAdmin = computed(() => {
    const user = this.authService.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    return (
      user.role === UserRole.SuperAdmin ||
      roleStr === 'superadmin' ||
      user.roleId === 1 ||
      user.roleLevel === 1
    );
  });

  readonly isSegregationRunning = computed(
    () => this.segregationStatus()?.state === 'Running' || this.startingSegregation()
  );

  selectedZone = computed(() => {
    const id = this.selectedZoneId();
    if (id === null) return null;
    return this.zones().find((z) => z.id === id) ?? null;
  });

  filteredZones = computed(() => {
    const query = this.searchQuery().trim().toLowerCase();
    const list = this.zones();
    if (!query) return list;
    return list.filter(
      (z) =>
        z.name.toLowerCase().includes(query) ||
        (z.code && z.code.toLowerCase().includes(query))
    );
  });

  filteredWards = computed(() => {
    const query = this.searchQuery().trim().toLowerCase();
    const list = this.wards();
    if (!query) return list;
    return list.filter(
      (w) =>
        w.name.toLowerCase().includes(query) ||
        String(w.wardNumber).includes(query)
    );
  });

  totalWardsCount = computed(() => this.wards().length);

  constructor(
    private readonly settingsService: SettingsService,
    private readonly authService: AuthService,
    private readonly alertService: AlertService,
    private readonly menuPermissionService: MenuPermissionService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadData();
    if (this.isSuperAdmin()) {
      this.loadSegregationOverview();
    }
  }

  ngOnDestroy(): void {
    this.stopPolling();
  }

  selectZone(zoneId: number | null): void {
    this.selectedZoneId.set(zoneId);
  }

  onAddZone(): void {
    const dialogRef = this.dialog.open<ZoneFormResult | undefined, ZoneFormDialogData>(
      ZoneFormDialogComponent,
      {
        data: { mode: 'add' },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.settingsService.createZone(result).subscribe({
        next: (res) => {
          this.saving.set(false);
          if (res?.zoneId) {
            this.selectedZoneId.set(res.zoneId);
          }
          this.alertService.success('Company Created', `"${result.name}" has been added.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Create Company',
            this.extractErrorMessage(err, 'Could not create company.')
          );
        },
      });
    });
  }

  onEditZone(zone: ZoneDetail, event: Event): void {
    event.stopPropagation();
    const dialogRef = this.dialog.open<ZoneFormResult | undefined, ZoneFormDialogData>(
      ZoneFormDialogComponent,
      {
        data: { mode: 'edit', zone },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.settingsService
        .updateZone(zone.id, {
          name: result.name,
          code: result.code,
          isActive: zone.isActive,
        })
        .subscribe({
          next: () => {
            this.saving.set(false);
            this.alertService.success('Company Updated', `"${result.name}" has been updated.`);
            this.loadData();
          },
          error: (err) => {
            this.saving.set(false);
            this.alertService.error(
              'Failed to Update Company',
              this.extractErrorMessage(err, 'Could not update company.')
            );
          },
        });
    });
  }

  onDeleteZone(zone: ZoneDetail, event: Event): void {
    event.stopPropagation();

    if (zone.documentCount > 0) {
      this.alertService.warning(
        'Cannot Remove Company',
        `"${zone.name}" currently has ${zone.documentCount} active document(s). Reassign or remove those documents first.`
      );
      return;
    }

    const dialogRef = this.dialog.open<boolean, ConfirmDialogData>(
      ConfirmDialogComponent,
      {
        data: {
          title: 'Remove Company',
          message: `Are you sure you want to remove "${zone.name}"?`,
          confirmText: 'Remove',
          cancelText: 'Cancel',
          confirmColor: 'danger',
        },
      }
    );

    dialogRef.closed.subscribe((confirmed) => {
      if (!confirmed) return;
      this.saving.set(true);
      this.settingsService.deleteZone(zone.id).subscribe({
        next: () => {
          this.saving.set(false);
          if (this.selectedZoneId() === zone.id) {
            this.selectedZoneId.set(null);
          }
          this.alertService.success('Company Removed', `"${zone.name}" has been removed.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Remove Company',
            this.extractErrorMessage(err, 'Could not remove company.')
          );
        },
      });
    });
  }

  onAddWard(_preselectedZoneId?: number | null): void {
    const maxNum = this.wards().reduce((m, w) => Math.max(m, w.wardNumber || 0), 0);

    const dialogRef = this.dialog.open<WardFormResult | undefined, WardFormDialogData>(
      WardFormDialogComponent,
      {
        data: {
          mode: 'add',
          defaultWardNumber: maxNum + 1,
        },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.settingsService.createWard(result).subscribe({
        next: () => {
          this.saving.set(false);
          this.alertService.success('Location Created', `"${result.name}" has been added.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Create Location',
            this.extractErrorMessage(err, 'Could not create location.')
          );
        },
      });
    });
  }

  onEditWard(ward: Ward): void {
    const dialogRef = this.dialog.open<WardFormResult | undefined, WardFormDialogData>(
      WardFormDialogComponent,
      {
        data: {
          mode: 'edit',
          ward,
        },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.settingsService
        .updateWard(ward.id, {
          name: result.name,
          wardNumber: result.wardNumber,
          zoneId: result.zoneId,
          isActive: ward.isActive,
        })
        .subscribe({
          next: () => {
            this.saving.set(false);
            this.alertService.success('Location Updated', `"${result.name}" has been updated.`);
            this.loadData();
          },
          error: (err) => {
            this.saving.set(false);
            this.alertService.error(
              'Failed to Update Location',
              this.extractErrorMessage(err, 'Could not update location.')
            );
          },
        });
    });
  }

  onDeactivateWard(ward: Ward): void {
    const dialogRef = this.dialog.open<boolean, ConfirmDialogData>(
      ConfirmDialogComponent,
      {
        data: {
          title: 'Remove / Deactivate Location',
          message: `Are you sure you want to remove/deactivate location "${ward.name}" (Location #${ward.wardNumber})?`,
          confirmText: 'Remove',
          cancelText: 'Cancel',
          confirmColor: 'danger',
        },
      }
    );

    dialogRef.closed.subscribe((confirmed) => {
      if (!confirmed) return;
      this.saving.set(true);
      this.settingsService.deactivateWard(ward.id).subscribe({
        next: () => {
          this.saving.set(false);
          this.alertService.success('Location Removed', `"${ward.name}" has been removed/deactivated.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Remove Location',
            this.extractErrorMessage(err, 'Could not remove location.')
          );
        },
      });
    });
  }

  onActivateWard(ward: Ward): void {
    this.saving.set(true);
    this.settingsService.activateWard(ward.id).subscribe({
      next: () => {
        this.saving.set(false);
        this.alertService.success('Location Activated', `"${ward.name}" is now active.`);
        this.loadData();
      },
      error: (err) => {
        this.saving.set(false);
        this.alertService.error(
          'Failed to Activate Location',
          this.extractErrorMessage(err, 'Could not activate location.')
        );
      },
    });
  }

  loadSegregationOverview(): void {
    this.loadingSegregation.set(true);
    this.settingsService.getSegregationPreview().subscribe({
      next: (preview) => {
        this.segregationPreview.set(preview);
        this.loadingSegregation.set(false);
      },
      error: () => {
        this.loadingSegregation.set(false);
      },
    });

    this.settingsService.getSegregationStatus().subscribe({
      next: (status) => {
        this.segregationStatus.set(status);
        if (status.state === 'Running') {
          this.startPolling();
        }
      },
    });
  }

  toggleSampleMoves(): void {
    this.showSampleMoves.update((v) => !v);
  }

  onSegregateAllDocuments(): void {
    if (this.isSegregationRunning()) return;

    const preview = this.segregationPreview();
    const pendingText = preview
      ? `${preview.pendingSegregationCount} document(s) will be moved into Zone / Block / Date (DD__MM__YYYY) folders (${preview.alreadySegregatedCount} already segregated).`
      : 'All unsegregated documents will be moved into Zone / Block / Date (DD__MM__YYYY) folders.';

    const dialogRef = this.dialog.open<boolean, ConfirmDialogData>(
      ConfirmDialogComponent,
      {
        data: {
          title: 'Segregate Existing Documents',
          message: `${pendingText} Files will be moved safely and database paths updated atomically. This operation is idempotent and can run in the background without downtime. Proceed?`,
          confirmText: 'Segregate All Now',
          cancelText: 'Cancel',
          confirmColor: 'primary',
        },
      }
    );

    dialogRef.closed.subscribe((confirmed) => {
      if (!confirmed) return;

      this.startingSegregation.set(true);
      this.settingsService.startFolderSegregation().subscribe({
        next: (res) => {
          this.startingSegregation.set(false);
          this.segregationStatus.set(res.status);
          this.startPolling();
        },
        error: (err) => {
          this.startingSegregation.set(false);
          this.alertService.error(
            'Segregation Failed to Start',
            err?.detail || err?.message || 'Could not start folder segregation.'
          );
        },
      });
    });
  }

  private startPolling(): void {
    if (this.pollTimer !== null) return;

    this.pollTimer = setInterval(() => {
      this.settingsService.getSegregationStatus().subscribe({
        next: (status) => {
          this.segregationStatus.set(status);
          if (status.state === 'Completed' || status.state === 'Failed') {
            this.stopPolling();
            this.settingsService.getSegregationPreview().subscribe({
              next: (preview) => this.segregationPreview.set(preview),
            });

            if (status.state === 'Completed') {
              if (status.errorCount > 0 || status.missingFilesCount > 0) {
                this.alertService.warning('Folder Segregation Completed with Notices', status.message ?? '');
              } else {
                this.alertService.success('Folder Segregation Completed', status.message ?? '', 5000);
              }
            } else {
              this.alertService.error('Folder Segregation Failed', status.message ?? 'Unknown error');
            }
          }
        },
        error: () => {
          this.stopPolling();
        },
      });
    }, 1500);
  }

  private stopPolling(): void {
    if (this.pollTimer !== null) {
      clearInterval(this.pollTimer);
      this.pollTimer = null;
    }
  }

  private loadData(): void {
    this.loading.set(true);
    forkJoin({
      zones: this.settingsService.getZones(),
      wards: this.settingsService.getWards(null, true),
    }).subscribe({
      next: ({ zones, wards }) => {
        this.zones.set(zones ?? []);
        this.wards.set(wards ?? []);

        const currentSelected = this.selectedZoneId();
        if (currentSelected !== null && !(zones ?? []).some((z) => z.id === currentSelected)) {
          this.selectedZoneId.set(null);
        }

        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.alertService.error(
          'Failed to Load Companies & Locations',
          this.extractErrorMessage(err, 'Unable to load companies and locations from the server.')
        );
      },
    });
  }

  private extractErrorMessage(err: any, fallback: string): string {
    if (!err) return fallback;
    if (typeof err === 'string') return err;
    return err.detail || err.message || err.title || fallback;
  }
}
