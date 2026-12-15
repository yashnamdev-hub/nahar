import { Component, signal, ChangeDetectionStrategy } from '@angular/core';

import { Router, RouterModule } from '@angular/router';

export interface PrecheckResult {
  fileName: string;
  fileSizeFormatted: string;
  width: number;
  height: number;
  resolutionStatus: 'PASS' | 'WARNING' | 'FAIL';
  aspectRatio: string;
  score: number; // 0 to 100
  feedbackMessages: string[];
}

@Component({
  selector: 'app-scan-guidelines',
  standalone: true,
  imports: [RouterModule],
  templateUrl: './scan-guidelines.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './scan-guidelines.component.scss',
})
export class ScanGuidelinesComponent {
  readonly activeTab = signal<'dos-donts' | 'records' | 'settings'>('dos-donts');

  // Interactive Pre-Check State
  readonly precheckResult = signal<PrecheckResult | null>(null);
  readonly checkingImage = signal<boolean>(false);
  readonly dragOver = signal<boolean>(false);
  readonly previewUrl = signal<string | null>(null);

  constructor(private readonly router: Router) {}

  setTab(tab: 'dos-donts' | 'records' | 'settings'): void {
    this.activeTab.set(tab);
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files[0]) {
      this.analyzeImage(input.files[0]);
    }
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.dragOver.set(true);
  }

  onDragLeave(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.dragOver.set(false);
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.dragOver.set(false);

    if (event.dataTransfer?.files && event.dataTransfer.files[0]) {
      this.analyzeImage(event.dataTransfer.files[0]);
    }
  }

  analyzeImage(file: File): void {
    if (!file.type.startsWith('image/')) {
      alert('Please upload an image file (JPEG, PNG, WEBP, or TIFF) to analyze.');
      return;
    }

    this.checkingImage.set(true);

    const reader = new FileReader();
    reader.onload = (e) => {
      const url = e.target?.result as string;
      this.previewUrl.set(url);

      const img = new Image();
      img.onload = () => {
        const width = img.naturalWidth;
        const height = img.naturalHeight;
        const sizeMb = file.size / (1024 * 1024);
        const maxDimension = Math.max(width, height);
        const gcd = this.getGcd(width, height);
        const aspect = `${width / gcd}:${height / gcd}`;

        let score = 100;
        let status: 'PASS' | 'WARNING' | 'FAIL' = 'PASS';
        const feedback: string[] = [];

        // Resolution checks
        if (maxDimension >= 2000) {
          feedback.push('✓ Excellent Resolution (>2000px). Text will be extracted with high accuracy.');
        } else if (maxDimension >= 1200) {
          score -= 20;
          status = 'WARNING';
          feedback.push('⚠️ Moderate Resolution (1200-2000px). Printed text will pass, but handwritten Gurmukhi might be less clear.');
        } else {
          score -= 50;
          status = 'FAIL';
          feedback.push('❌ Low Resolution (<1200px). OCR accuracy will drop significantly. Please retake at higher resolution.');
        }

        // Aspect ratio / Crop check heuristic
        const ratio = width / height;
        if (ratio > 2.5 || ratio < 0.4) {
          score -= 15;
          if (status !== 'FAIL') status = 'WARNING';
          feedback.push('⚠️ Extreme Aspect Ratio. Verify all 4 corners of the document are visible without being cropped.');
        } else {
          feedback.push('✓ Standard Page Proportions detected.');
        }

        // File size / compression check
        if (sizeMb < 0.2) {
          score -= 15;
          if (status !== 'FAIL') status = 'WARNING';
          feedback.push('⚠️ File size is very small (<200 KB). Check if image compression destroyed handwritten ink details.');
        } else {
          feedback.push(`✓ File size (${sizeMb.toFixed(2)} MB) is appropriate for high-detail OCR.`);
        }

        feedback.push('✓ Pre-processing will automatically handle Deskewing & Denoising.');

        this.precheckResult.set({
          fileName: file.name,
          fileSizeFormatted: `${sizeMb.toFixed(2)} MB`,
          width,
          height,
          resolutionStatus: status,
          aspectRatio: aspect,
          score: Math.max(score, 10),
          feedbackMessages: feedback,
        });

        this.checkingImage.set(false);
      };

      img.src = url;
    };

    reader.readAsDataURL(file);
  }

  resetPrecheck(): void {
    this.precheckResult.set(null);
    this.previewUrl.set(null);
  }

  proceedToUpload(): void {
    this.router.navigate(['/documents/upload']);
  }

  proceedToBatch(): void {
    this.router.navigate(['/batch']);
  }

  private getGcd(a: number, b: number): number {
    return b === 0 ? a : this.getGcd(b, a % b);
  }
}
