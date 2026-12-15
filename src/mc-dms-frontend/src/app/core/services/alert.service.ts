import { Injectable } from '@angular/core';
import Swal, { SweetAlertResult } from 'sweetalert2';

@Injectable({
  providedIn: 'root',
})
export class AlertService {
  private readonly primaryColor = '#1e3a8a'; // MC Navy Primary
  private readonly dangerColor = '#ef4444';  // Status Rejected Red

  /**
   * Display a success alert or toast message.
   */
  success(title: string, message?: string, timer: number = 3000): Promise<SweetAlertResult> {
    return Swal.fire({
      icon: 'success',
      title,
      text: message,
      timer: timer > 0 ? timer : undefined,
      timerProgressBar: timer > 0,
      showConfirmButton: timer <= 0,
      confirmButtonColor: this.primaryColor,
      customClass: {
        popup: 'mc-swal-popup',
        title: 'mc-swal-title',
      },
    });
  }

  /**
   * Display an error alert message.
   */
  error(title: string, message?: string): Promise<SweetAlertResult> {
    return Swal.fire({
      icon: 'error',
      title,
      text: message,
      confirmButtonColor: this.primaryColor,
      customClass: {
        popup: 'mc-swal-popup',
        title: 'mc-swal-title',
      },
    });
  }

  /**
   * Display a warning alert message.
   */
  warning(title: string, message?: string): Promise<SweetAlertResult> {
    return Swal.fire({
      icon: 'warning',
      title,
      text: message,
      confirmButtonColor: this.primaryColor,
      customClass: {
        popup: 'mc-swal-popup',
        title: 'mc-swal-title',
      },
    });
  }

  /**
   * Display an informational alert message.
   */
  info(title: string, message?: string): Promise<SweetAlertResult> {
    return Swal.fire({
      icon: 'info',
      title,
      text: message,
      confirmButtonColor: this.primaryColor,
      customClass: {
        popup: 'mc-swal-popup',
        title: 'mc-swal-title',
      },
    });
  }

  /**
   * Display a confirmation dialog modal (returns true if confirmed).
   */
  async confirm(
    title: string,
    message: string,
    confirmText: string = 'Yes, Proceed',
    cancelText: string = 'Cancel',
    isDanger: boolean = false
  ): Promise<boolean> {
    const result = await Swal.fire({
      icon: isDanger ? 'warning' : 'question',
      title,
      text: message,
      showCancelButton: true,
      confirmButtonText: confirmText,
      cancelButtonText: cancelText,
      confirmButtonColor: isDanger ? this.dangerColor : this.primaryColor,
      cancelButtonColor: '#64748b',
      reverseButtons: true,
      customClass: {
        popup: 'mc-swal-popup',
        title: 'mc-swal-title',
      },
    });

    return result.isConfirmed;
  }

  /**
   * Display a success confirmation modal with an explicit confirm/acknowledge button.
   */
  confirmSuccess(title: string, message: string, confirmButtonText: string = 'OK'): Promise<SweetAlertResult> {
    return Swal.fire({
      icon: 'success',
      title,
      text: message,
      showConfirmButton: true,
      confirmButtonText,
      confirmButtonColor: this.primaryColor,
      customClass: {
        popup: 'mc-swal-popup',
        title: 'mc-swal-title',
      },
    });
  }

  /**
   * Display a rich HTML success confirmation modal with an explicit confirm/acknowledge button.
   */
  confirmSuccessHtml(title: string, htmlContent: string, confirmButtonText: string = 'OK'): Promise<SweetAlertResult> {
    return Swal.fire({
      icon: 'success',
      title,
      html: htmlContent,
      showConfirmButton: true,
      confirmButtonText,
      confirmButtonColor: this.primaryColor,
      customClass: {
        popup: 'mc-swal-popup',
        title: 'mc-swal-title',
      },
    });
  }
}

