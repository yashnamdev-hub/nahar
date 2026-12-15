import { Component, OnInit, OnDestroy, signal, HostListener, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ActivatedRoute, RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';

export interface SharedDocInfo {
  shareLinkId: string;
  documentTitle: string;
  filename: string;
  contentType: string;
  storageUrl: string;
  isRedacted: boolean;
  watermarkText: string;
  expiresAt: string;
  viewCount: number;
  maxViews: number | null;
  allowDownload: boolean;
  allowPrint: boolean;
  requireOtp: boolean;
  recipientPhoneMasked?: string;
  targetAudienceType?: string;
}

@Component({
  selector: 'app-shared-viewer',
  standalone: true,
  imports: [CommonModule, RouterModule, FormsModule],
  templateUrl: './shared-viewer.component.html',
  styleUrls: ['./shared-viewer.component.scss'],
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class SharedViewerComponent implements OnInit, OnDestroy {
  token = signal<string>('');
  loading = signal(true);
  error = signal<string | null>(null);
  errorCode = signal<number | null>(null);

  // Authentication challenges
  needsPasscode = signal(false);
  needsOtp = signal(false);
  needsLogin = signal(false);
  passcode = signal('');
  otpCode = signal('');
  otpSent = signal(false);
  otpSending = signal(false);
  otpError = signal<string | null>(null);

  // Unlocked document details
  docInfo = signal<SharedDocInfo | null>(null);
  previewType = signal<'pdf' | 'image' | 'text' | 'other'>('other');
  safeContentUrl = signal<SafeResourceUrl | null>(null);
  textContent = signal<string | null>(null);

  // Expiration countdown
  timeRemaining = signal<string>('');
  private timerInterval: any = null;

  constructor(
    private readonly route: ActivatedRoute,
    private readonly api: ApiService,
    private readonly authService: AuthService,
    private readonly sanitizer: DomSanitizer
  ) {}

  ngOnInit(): void {
    const routeToken = this.route.snapshot.paramMap.get('token') || '';
    this.token.set(routeToken);

    if (!routeToken) {
      this.error.set('No share access token provided.');
      this.loading.set(false);
      return;
    }

    this.loadSharedDocument();
  }

  ngOnDestroy(): void {
    if (this.timerInterval) {
      clearInterval(this.timerInterval);
    }
  }

  // Anti-tamper & view-only keyboard and clipboard guard
  @HostListener('contextmenu', ['$event'])
  onContextMenu(event: MouseEvent): void {
    if (this.docInfo() && !this.docInfo()!.allowDownload) {
      event.preventDefault();
    }
  }

  @HostListener('keydown', ['$event'])
  onKeyDown(event: KeyboardEvent): void {
    if (this.docInfo() && !this.docInfo()!.allowDownload) {
      // Prevent Ctrl+S (Save), Ctrl+P (Print), Ctrl+U (View Source)
      if (
        (event.ctrlKey || event.metaKey) &&
        (event.key === 's' || event.key === 'S' ||
         event.key === 'p' || event.key === 'P' ||
         event.key === 'u' || event.key === 'U')
      ) {
        event.preventDefault();
        event.stopPropagation();
      }
    }
  }

  loadSharedDocument(): void {
    this.loading.set(true);
    this.error.set(null);
    this.errorCode.set(null);

    let url = `/api/v1/shared/${this.token()}`;
    const params: string[] = [];
    if (this.passcode()) params.push(`passcode=${encodeURIComponent(this.passcode())}`);
    if (this.otpCode()) params.push(`otp=${encodeURIComponent(this.otpCode())}`);
    if (params.length > 0) url += `?${params.join('&')}`;

    this.api.get<SharedDocInfo>(url).subscribe({
      next: (info) => {
        this.docInfo.set(info);
        this.needsPasscode.set(false);
        this.needsOtp.set(false);
        this.needsLogin.set(false);
        this.setupDocumentPreview(info);
        this.startCountdown(info.expiresAt);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        const status = err?.status;
        this.errorCode.set(status);

        if (status === 401) {
          this.needsLogin.set(true);
          this.error.set('Authentication required. You must log in with an authorized Nahar Developers DMS account to access this document.');
        } else if (status === 403) {
          const detail = (err?.detail || '').toLowerCase();
          if (detail.includes('otp')) {
            this.needsOtp.set(true);
            this.error.set(err?.detail || 'Please enter the WhatsApp OTP sent to your registered phone.');
          } else if (detail.includes('passcode')) {
            this.needsPasscode.set(true);
            this.error.set(err?.detail || 'This shared document is protected by a passcode.');
          } else {
            this.error.set(err?.detail || 'Access denied for this shared document.');
          }
        } else if (status === 410) {
          this.error.set(err?.detail || 'This share link has expired or reached its maximum view limit.');
        } else if (status === 404) {
          this.error.set('The requested share link was not found or has been deactivated.');
        } else {
          this.error.set(err?.detail || 'Failed to open shared document.');
        }
      },
    });
  }

  sendWhatsAppOtp(): void {
    this.otpSending.set(true);
    this.otpError.set(null);

    this.api.post(`/api/v1/shared/${this.token()}/send-otp`, {}).subscribe({
      next: () => {
        this.otpSending.set(false);
        this.otpSent.set(true);
      },
      error: (err) => {
        this.otpSending.set(false);
        this.otpError.set(err?.detail || 'Could not send WhatsApp OTP. Please try again.');
      },
    });
  }

  submitChallenge(): void {
    this.loadSharedDocument();
  }

  private setupDocumentPreview(info: SharedDocInfo): void {
    const mime = (info.contentType || '').toLowerCase();
    const filename = (info.filename || '').toLowerCase();

    // Construct backend streaming inline preview URL
    let streamUrl = `/api/v1/shared/${this.token()}/content`;
    const params: string[] = [];
    if (this.passcode()) params.push(`passcode=${encodeURIComponent(this.passcode())}`);
    if (this.otpCode()) params.push(`otp=${encodeURIComponent(this.otpCode())}`);
    if (params.length > 0) streamUrl += `?${params.join('&')}`;

    if (mime.includes('pdf') || filename.endsWith('.pdf')) {
      this.previewType.set('pdf');
      // Append toolbar=0 to hide browser PDF viewer download/print buttons
      const viewerOptions = info.allowDownload ? '' : '#toolbar=0&navpanes=0';
      this.safeContentUrl.set(
        this.sanitizer.bypassSecurityTrustResourceUrl(`${streamUrl}${viewerOptions}`)
      );
    } else if (
      mime.startsWith('image/') ||
      filename.endsWith('.jpg') ||
      filename.endsWith('.jpeg') ||
      filename.endsWith('.png') ||
      filename.endsWith('.webp')
    ) {
      this.previewType.set('image');
      this.safeContentUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(streamUrl));
    } else if (mime.startsWith('text/') || filename.endsWith('.txt')) {
      this.previewType.set('text');
      this.safeContentUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(streamUrl));
    } else {
      this.previewType.set('other');
      this.safeContentUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(streamUrl));
    }
  }

  private startCountdown(expiresAt: string): void {
    const updateCountdown = () => {
      const now = new Date().getTime();
      const exp = new Date(expiresAt).getTime();
      const diff = exp - now;

      if (diff <= 0) {
        this.timeRemaining.set('Expired');
        if (this.timerInterval) clearInterval(this.timerInterval);
        return;
      }

      const days = Math.floor(diff / (1000 * 60 * 60 * 24));
      const hours = Math.floor((diff % (1000 * 60 * 60 * 24)) / (1000 * 60 * 60));
      const minutes = Math.floor((diff % (1000 * 60 * 60)) / (1000 * 60));

      if (days > 0) {
        this.timeRemaining.set(`${days}d ${hours}h left`);
      } else {
        this.timeRemaining.set(`${hours}h ${minutes}m left`);
      }
    };

    updateCountdown();
    this.timerInterval = setInterval(updateCountdown, 60000);
  }

  onDownload(): void {
    if (!this.docInfo()?.allowDownload) return;
    let downloadUrl = `/api/v1/shared/${this.token()}/download`;
    const params: string[] = [];
    if (this.passcode()) params.push(`passcode=${encodeURIComponent(this.passcode())}`);
    if (this.otpCode()) params.push(`otp=${encodeURIComponent(this.otpCode())}`);
    if (params.length > 0) downloadUrl += `?${params.join('&')}`;

    window.open(downloadUrl, '_blank');
  }
}
