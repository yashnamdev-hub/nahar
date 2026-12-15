import { Component, Inject, signal, computed, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { AuthService } from '../../../core/services/auth.service';
import { ApiService } from '../../../core/services/api.service';
import { DisallowSpacesDirective, TrimOnBlurDirective } from '../../../shared/directives';

export interface ShareDocumentDialogData {
  documentId: string;
  documentTitle: string;
}

export interface ShareLinkResponse {
  shareLinkId: string;
  accessToken: string;
  expiresAt: string;
}

@Component({
  selector: 'app-share-document-dialog',
  standalone: true,
  imports: [FormsModule, DisallowSpacesDirective, TrimOnBlurDirective],
  templateUrl: './share-document-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./share-document-dialog.component.scss'],
})
export class ShareDocumentDialogComponent {
  // Form state
  isRedacted = signal(false);
  passcode = signal('');
  expirationDays = signal(7);
  maxViews = signal<number | null>(null);

  // Audience & View-Only Controls
  targetAudienceType = signal<'ANYONE_WITH_PASSCODE' | 'SPECIFIC_USERS' | 'SPECIFIC_ROLES' | 'EXTERNAL_PARTY'>('ANYONE_WITH_PASSCODE');
  recipientPhone = signal('');
  requireOtp = signal(false);
  allowDownload = signal(false); // Default: Strict View-Only (No Download)
  allowPrint = signal(false);

  // UI state
  generating = signal(false);
  shareLink = signal<string | null>(null);
  copied = signal(false);
  error = signal<string | null>(null);

  // Watermark preview
  watermarkText = computed(() => {
    const user = this.authService.currentUser();
    const now = new Date();
    const dateStr = now.toLocaleDateString('en-IN', {
      day: '2-digit',
      month: 'short',
      year: 'numeric',
    });
    const userName = user?.fullName || user?.username || 'User';
    const mode = this.allowDownload() ? 'Authorized Share' : 'VIEW-ONLY STRICT';
    const audience = this.targetAudienceType() === 'EXTERNAL_PARTY' && this.recipientPhone()
      ? `Recipient: ${this.recipientPhone()}`
      : `By: ${userName}`;
    return `NAHAR DEVELOPERS DMS | ${mode} | ${audience} | ${dateStr}`;
  });

  constructor(
    public dialogRef: DialogRef<ShareLinkResponse | null>,
    @Inject(DIALOG_DATA) public data: ShareDocumentDialogData,
    private readonly authService: AuthService,
    private readonly api: ApiService
  ) {}

  onAudienceChange(type: 'ANYONE_WITH_PASSCODE' | 'SPECIFIC_USERS' | 'SPECIFIC_ROLES' | 'EXTERNAL_PARTY'): void {
    this.targetAudienceType.set(type);
    if (type === 'EXTERNAL_PARTY') {
      this.requireOtp.set(true);
    }
  }

  onGenerateLink(): void {
    // Validate expiration
    const days = this.expirationDays();
    if (days < 1 || days > 30) {
      this.error.set('Expiration must be between 1 and 30 days.');
      return;
    }

    if (this.targetAudienceType() === 'EXTERNAL_PARTY' && !this.recipientPhone().trim()) {
      this.error.set('Please provide recipient mobile number for WhatsApp verification.');
      return;
    }

    this.error.set(null);
    this.generating.set(true);

    const body: Record<string, unknown> = {
      isRedacted: this.isRedacted(),
      expirationDays: days,
      targetAudienceType: this.targetAudienceType(),
      allowDownload: this.allowDownload(),
      allowPrint: this.allowPrint(),
      requireOtp: this.requireOtp(),
    };

    if (this.recipientPhone().trim()) {
      body['recipientPhone'] = this.recipientPhone().trim();
    }

    if (this.passcode()) {
      body['passcode'] = this.passcode();
    }

    if (this.maxViews() !== null && this.maxViews()! > 0) {
      body['maxViews'] = this.maxViews();
    }

    this.api
      .post<ShareLinkResponse>(
        `/api/v1/documents/${this.data.documentId}/share`,
        body
      )
      .subscribe({
        next: (response) => {
          const link = `${window.location.origin}/shared/${response.accessToken}`;
          this.shareLink.set(link);
          this.generating.set(false);
        },
        error: (err) => {
          this.error.set(err?.detail || 'Failed to generate share link. Please try again.');
          this.generating.set(false);
        },
      });
  }

  onCopyLink(): void {
    const link = this.shareLink();
    if (!link) return;

    navigator.clipboard.writeText(link).then(() => {
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 2000);
    });
  }

  onClose(): void {
    this.dialogRef.close(null);
  }

  onExpirationInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    let value = parseInt(input.value, 10);
    if (isNaN(value)) value = 7;
    if (value < 1) value = 1;
    if (value > 30) value = 30;
    this.expirationDays.set(value);
  }

  onMaxViewsInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const value = input.value ? parseInt(input.value, 10) : null;
    this.maxViews.set(value);
  }
}
