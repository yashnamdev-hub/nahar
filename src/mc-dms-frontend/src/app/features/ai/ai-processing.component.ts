import { Component, signal, computed, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';

import {
  AiService,
  PreprocessResponse,
  OcrResponse,
  ClassifyResponse,
  SummarizeResponse,
  OcrPipelineResponse,
  OcrTextRegion,
} from './ai.service';

type ProcessingStatus = 'idle' | 'loading' | 'success' | 'error';

@Component({
  selector: 'app-ai-processing',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './ai-processing.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./ai-processing.component.scss'],
})
export class AiProcessingComponent {
  // Step 2 Preprocessing state
  preprocessStatus = signal<ProcessingStatus>('idle');
  preprocessResult = signal<PreprocessResponse | null>(null);
  preprocessError = signal('');
  originalPreviewUrl = signal<string | null>(null);
  activeViewMode = signal<'side-by-side' | 'enhanced' | 'original'>('side-by-side');
  manualRotationAngle = signal<number>(0);

  // Document ID input (Step 3+ workflow)
  documentId = signal('');

  // Legacy OCR state (Step 3 basic)
  ocrLanguage = signal<'english' | 'punjabi' | 'mixed'>('english');
  ocrStatus = signal<ProcessingStatus>('idle');
  ocrResult = signal<OcrResponse | null>(null);
  ocrError = signal('');

  // Step 3 Pipeline state
  pipelineLanguage = signal<'english' | 'punjabi' | 'hindi' | 'mixed'>('mixed');
  pipelineStatus = signal<ProcessingStatus>('idle');
  pipelineResult = signal<OcrPipelineResponse | null>(null);
  pipelineError = signal('');
  selectedRegion = signal<OcrTextRegion | null>(null);

  // Classification state
  classifyStatus = signal<ProcessingStatus>('idle');
  classifyResult = signal<ClassifyResponse | null>(null);
  classifyError = signal('');

  // Summarize state
  summarizeLanguage = signal<'english' | 'punjabi' | 'mixed'>('english');
  summarizeStatus = signal<ProcessingStatus>('idle');
  summarizeResult = signal<SummarizeResponse | null>(null);
  summarizeError = signal('');

  // Computed
  hasDocumentId = computed(() => this.documentId().trim().length > 0);

  constructor(private readonly aiService: AiService) {}

  onPreprocessFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files[0]) {
      this.runPreprocess(input.files[0]);
    }
  }

  runPreprocess(file: File): void {
    this.preprocessStatus.set('loading');
    this.preprocessError.set('');
    this.preprocessResult.set(null);
    this.manualRotationAngle.set(0);

    // Set original preview URL
    const reader = new FileReader();
    reader.onload = (e) => this.originalPreviewUrl.set(e.target?.result as string);
    reader.readAsDataURL(file);

    this.aiService.preprocessFile(file).subscribe({
      next: (res) => {
        this.preprocessResult.set(res);
        this.preprocessStatus.set('success');
      },
      error: (err) => {
        this.preprocessError.set(err.detail || 'Step 2 Image Preprocessing & Gatekeeping failed.');
        this.preprocessStatus.set('error');
      },
    });
  }

  setViewMode(mode: 'side-by-side' | 'enhanced' | 'original'): void {
    this.activeViewMode.set(mode);
  }

  rotateManual(angleDelta: number): void {
    this.manualRotationAngle.update((curr) => (curr + angleDelta + 360) % 360);
  }

  onDocumentIdChange(value: string): void {
    this.documentId.set(value);
  }

  onOcrLanguageChange(value: string): void {
    this.ocrLanguage.set(value as 'english' | 'punjabi' | 'mixed');
  }

  onPipelineLanguageChange(value: string): void {
    this.pipelineLanguage.set(value as 'english' | 'punjabi' | 'hindi' | 'mixed');
  }

  onSummarizeLanguageChange(value: string): void {
    this.summarizeLanguage.set(value as 'english' | 'punjabi' | 'mixed');
  }

  runOcr(): void {
    if (!this.hasDocumentId()) return;

    this.ocrStatus.set('loading');
    this.ocrError.set('');
    this.ocrResult.set(null);

    this.aiService
      .runOcr({ documentId: this.documentId(), language: this.ocrLanguage() })
      .subscribe({
        next: (response) => {
          this.ocrResult.set(response);
          this.ocrStatus.set('success');
        },
        error: (err) => {
          this.ocrError.set(err.detail || 'OCR processing failed');
          this.ocrStatus.set('error');
        },
      });
  }

  // ─── Step 3 Pipeline ────────────────────────────────────────────────────────

  runOcrPipeline(): void {
    if (!this.hasDocumentId()) return;

    this.pipelineStatus.set('loading');
    this.pipelineError.set('');
    this.pipelineResult.set(null);
    this.selectedRegion.set(null);

    this.aiService
      .runOcrPipeline(this.documentId(), { language: this.pipelineLanguage() })
      .subscribe({
        next: (response) => {
          this.pipelineResult.set(response);
          this.pipelineStatus.set('success');
        },
        error: (err) => {
          this.pipelineError.set(err.detail || err.message || 'Step 3 OCR Pipeline failed');
          this.pipelineStatus.set('error');
        },
      });
  }

  selectRegion(region: OcrTextRegion): void {
    this.selectedRegion.set(region);
  }

  clearSelectedRegion(): void {
    this.selectedRegion.set(null);
  }

  // ─── Steps 4 & 5 ───────────────────────────────────────────────────────────

  runClassify(): void {
    if (!this.hasDocumentId()) return;

    this.classifyStatus.set('loading');
    this.classifyError.set('');
    this.classifyResult.set(null);

    this.aiService
      .classify({ documentId: this.documentId() })
      .subscribe({
        next: (response) => {
          this.classifyResult.set(response);
          this.classifyStatus.set('success');
        },
        error: (err) => {
          this.classifyError.set(err.detail || 'Classification failed');
          this.classifyStatus.set('error');
        },
      });
  }

  runSummarize(): void {
    if (!this.hasDocumentId()) return;

    this.summarizeStatus.set('loading');
    this.summarizeError.set('');
    this.summarizeResult.set(null);

    this.aiService
      .summarize({ documentId: this.documentId(), language: this.summarizeLanguage() })
      .subscribe({
        next: (response) => {
          this.summarizeResult.set(response);
          this.summarizeStatus.set('success');
        },
        error: (err) => {
          this.summarizeError.set(err.detail || 'Summarization failed');
          this.summarizeStatus.set('error');
        },
      });
  }

  // ─── Helpers ────────────────────────────────────────────────────────────────

  getConfidenceClass(confidence: number): string {
    if (confidence >= 0.85) return 'confidence-high';
    if (confidence >= 0.70) return 'confidence-medium';
    return 'confidence-low';
  }

  getConfidenceLabel(confidence: number): string {
    if (confidence >= 0.85) return 'HIGH';
    if (confidence >= 0.70) return 'MEDIUM';
    return 'LOW';
  }

  formatConfidence(confidence: number): string {
    return `${(confidence * 100).toFixed(1)}%`;
  }

  formatDuration(ms: number): string {
    if (ms < 1000) return `${ms}ms`;
    return `${(ms / 1000).toFixed(2)}s`;
  }
}
