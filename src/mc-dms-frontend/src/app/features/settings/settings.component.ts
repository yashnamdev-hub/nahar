import { Component, OnInit, OnDestroy, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { Dialog } from '@angular/cdk/dialog';
import { AuthService } from '../../core/services/auth.service';
import { AlertService } from '../../core/services/alert.service';
import { UserRole } from '../../core/models/user.model';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../shared/components';
import {
  SettingsService,
  Ward,
  SegregationPreview,
  SegregationStatus,
} from './settings.service';
import { WardFormDialogComponent, WardFormDialogData, WardFormResult } from './ward-form-dialog.component';

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [],
  templateUrl: './settings.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./settings.component.scss'],
})
export class SettingsComponent implements OnInit, OnDestroy {
  wards = signal<Ward[]>([]);
  loading = signal(true);

  // Storage Folder Segregation state (Super Admin only)
  segregationPreview = signal<SegregationPreview | null>(null);
  segregationStatus = signal<SegregationStatus | null>(null);
  loadingSegregation = signal(false);
  startingSegregation = signal(false);
  showSampleMoves = signal(false);
  private pollTimer: ReturnType<typeof setInterval> | null = null;

  /** Zonal_Admin (level 4) and above can manage wards */
  canManage = computed(() => this.authService.hasMinimumLevel(4));

  /** Only Super_Admin can execute global document folder segregation */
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

  /** Available zones — in production would be fetched from API based on user role */
  private readonly zones = computed(() => {
    const user = this.authService.currentUser();
    if (!user) return [];
    // Zonal_Admin sees only their zone; Super_Admin sees all
    return [{ id: user.zoneId, name: user.zoneName }];
  });

  constructor(
    private readonly settingsService: SettingsService,
    private readonly authService: AuthService,
    private readonly alertService: AlertService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadWards();
    if (this.isSuperAdmin()) {
      this.loadSegregationOverview();
    }
  }

  ngOnDestroy(): void {
    this.stopPolling();
  }

  onAddWard(): void {
    const dialogRef = this.dialog.open<WardFormResult | null, WardFormDialogData>(
      WardFormDialogComponent,
      {
        data: {
          mode: 'add',
          zones: this.zones(),
        },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (result) {
        this.settingsService.createWard(result).subscribe({
          next: () => this.loadWards(),
        });
      }
    });
  }

  onEditWard(ward: Ward): void {
    const dialogRef = this.dialog.open<WardFormResult | null, WardFormDialogData>(
      WardFormDialogComponent,
      {
        data: {
          mode: 'edit',
          ward: {
            id: ward.id,
            name: ward.name,
            wardNumber: ward.wardNumber,
            zoneId: ward.zoneId,
          },
          zones: this.zones(),
        },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (result) {
        this.settingsService
          .updateWard(ward.id, { name: result.name, wardNumber: result.wardNumber })
          .subscribe({
            next: () => this.loadWards(),
          });
      }
    });
  }

  onDeactivateWard(ward: Ward): void {
    const dialogRef = this.dialog.open<boolean, ConfirmDialogData>(
      ConfirmDialogComponent,
      {
        data: {
          title: 'Deactivate Block',
          message: `Are you sure you want to deactivate block "${ward.name}" (Block #${ward.wardNumber})? Existing documents will remain associated but no new documents can be assigned to this block.`,
          confirmText: 'Deactivate',
          cancelText: 'Cancel',
          confirmColor: 'danger',
        },
      }
    );

    dialogRef.closed.subscribe((confirmed) => {
      if (confirmed) {
        this.settingsService.deactivateWard(ward.id).subscribe({
          next: () => this.loadWards(),
        });
      }
    });
  }

  onActivateWard(ward: Ward): void {
    this.settingsService.activateWard(ward.id).subscribe({
      next: () => this.loadWards(),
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

  private loadWards(): void {
    this.loading.set(true);
    this.settingsService.getWards().subscribe({
      next: (wards) => {
        this.wards.set(wards);
        this.loading.set(false);
      },
      error: () => {
        this.wards.set([]);
        this.loading.set(false);
      },
    });
  }
}
