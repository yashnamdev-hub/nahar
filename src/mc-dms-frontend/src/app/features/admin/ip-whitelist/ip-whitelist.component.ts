import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Dialog } from '@angular/cdk/dialog';
import { IpWhitelistService, IpWhitelistEntry } from './ip-whitelist.service';
import { DateFormatPipe } from '../../../shared/pipes/date-format.pipe';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components';

@Component({
  selector: 'app-ip-whitelist',
  standalone: true,
  imports: [CommonModule, FormsModule, DateFormatPipe],
  templateUrl: './ip-whitelist.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./ip-whitelist.component.scss'],
})
export class IpWhitelistComponent implements OnInit {
  entries = signal<IpWhitelistEntry[]>([]);
  loading = signal(true);
  removingId = signal<string | null>(null);
  showAddForm = signal(false);
  submitting = signal(false);

  // Form fields
  newIpAddress = signal('');
  newDescription = signal('');
  ipError = signal<string | null>(null);

  isEmpty = computed(() => !this.loading() && this.entries().length === 0);
  totalCount = computed(() => this.entries().length);

  // IPv4 and IPv6 validation patterns
  private readonly ipv4Pattern =
    /^(?:(?:25[0-5]|2[0-4]\d|[01]?\d\d?)\.){3}(?:25[0-5]|2[0-4]\d|[01]?\d\d?)$/;
  private readonly ipv6Pattern =
    /^(?:[0-9a-fA-F]{1,4}:){7}[0-9a-fA-F]{1,4}$|^(?:[0-9a-fA-F]{1,4}:){1,7}:$|^(?:[0-9a-fA-F]{1,4}:){1,6}:[0-9a-fA-F]{1,4}$|^(?:[0-9a-fA-F]{1,4}:){1,5}(?::[0-9a-fA-F]{1,4}){1,2}$|^(?:[0-9a-fA-F]{1,4}:){1,4}(?::[0-9a-fA-F]{1,4}){1,3}$|^(?:[0-9a-fA-F]{1,4}:){1,3}(?::[0-9a-fA-F]{1,4}){1,4}$|^(?:[0-9a-fA-F]{1,4}:){1,2}(?::[0-9a-fA-F]{1,4}){1,5}$|^[0-9a-fA-F]{1,4}:(?::[0-9a-fA-F]{1,4}){1,6}$|^:(?::[0-9a-fA-F]{1,4}){1,7}$|^::$|^::1$/;

  constructor(
    private readonly ipWhitelistService: IpWhitelistService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadEntries();
  }

  toggleAddForm(): void {
    this.showAddForm.update((v) => !v);
    if (!this.showAddForm()) {
      this.resetForm();
    }
  }

  onIpAddressChange(value: string): void {
    this.newIpAddress.set(value);
    this.ipError.set(null);
  }

  onDescriptionChange(value: string): void {
    this.newDescription.set(value);
  }

  validateIpAddress(ip: string): boolean {
    const trimmed = ip.trim();
    if (!trimmed) {
      this.ipError.set('IP address is required.');
      return false;
    }
    if (!this.ipv4Pattern.test(trimmed) && !this.ipv6Pattern.test(trimmed)) {
      this.ipError.set('Enter a valid IPv4 or IPv6 address.');
      return false;
    }
    // Check for duplicates
    const existing = this.entries().find((e) => e.ipAddress === trimmed);
    if (existing) {
      this.ipError.set('This IP address is already whitelisted.');
      return false;
    }
    this.ipError.set(null);
    return true;
  }

  onSubmit(): void {
    const ip = this.newIpAddress().trim();
    if (!this.validateIpAddress(ip)) return;

    this.submitting.set(true);
    this.ipWhitelistService
      .addIp({
        ipAddress: ip,
        description: this.newDescription().trim() || undefined,
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.resetForm();
          this.showAddForm.set(false);
          this.loadEntries();
        },
        error: () => {
          this.submitting.set(false);
          this.ipError.set('Failed to add IP address. Please try again.');
        },
      });
  }

  onRemove(entry: IpWhitelistEntry): void {
    const dialogRef = this.dialog.open<boolean>(ConfirmDialogComponent, {
      data: {
        title: 'Remove IP Address',
        message: `Are you sure you want to remove "${entry.ipAddress}" from the whitelist? This may affect access for users connecting from this IP.`,
        confirmText: 'Remove',
        cancelText: 'Cancel',
        confirmColor: 'danger',
      } as ConfirmDialogData,
    });

    dialogRef.closed.subscribe((confirmed) => {
      if (confirmed) {
        this.removingId.set(entry.id);
        this.ipWhitelistService.removeIp(entry.id).subscribe({
          next: () => {
            this.removingId.set(null);
            this.loadEntries();
          },
          error: () => {
            this.removingId.set(null);
          },
        });
      }
    });
  }

  private loadEntries(): void {
    this.loading.set(true);
    this.ipWhitelistService.getWhitelistedIps().subscribe({
      next: (entries) => {
        this.entries.set(entries);
        this.loading.set(false);
      },
      error: () => {
        this.entries.set([]);
        this.loading.set(false);
      },
    });
  }

  private resetForm(): void {
    this.newIpAddress.set('');
    this.newDescription.set('');
    this.ipError.set(null);
  }
}
