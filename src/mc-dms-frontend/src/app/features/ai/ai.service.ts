import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface PreprocessResponse {
  filename: string;
  isPassedGatekeeper: boolean;
  qualityScore: number;
  blurScore: number;
  brightnessIndex: number;
  resolutionStatus: string;
  boundaryStatus: string;
  estimatedDeskewAngle: number;
  rejectionReasons: string[];
  enhancedBase64Image: string;
}

export interface OcrRequest {
  documentId: string;
  language: 'english' | 'punjabi' | 'mixed';
}

export interface OcrResponse {
  extractedText: string;
  detectedLanguage: string;
  confidence: number;
  usedFallback: boolean;
}

export interface ClassifyRequest {
  documentId: string;
}

export interface ClassifyResponse {
  classification: string;
  confidence: number;
  suggestedTags: string[];
}

export interface SummarizeRequest {
  documentId: string;
  language: 'english' | 'punjabi' | 'mixed';
}

export interface SummarizeResponse {
  summary: string;
  language: string;
  keyPoints: string[];
}

// ─── Step 3 OCR Pipeline Types ──────────────────────────────────────────────────

export interface OcrPipelineRequest {
  language?: 'english' | 'punjabi' | 'hindi' | 'mixed';
}

export interface OcrTextRegion {
  text: string;
  x: number;
  y: number;
  width: number;
  height: number;
  detectedLanguage: string;
  confidence: number;
  isHandwritten: boolean;
}

export interface OcrPipelineMetrics {
  ocrExtractionMs: number;
  classificationMs: number;
  totalMs: number;
  totalRegions: number;
  handwrittenRegions: number;
  printedRegions: number;
}

export interface OcrPipelineResponse {
  documentId: string;
  extractedText: string;
  detectedLanguage: string;
  overallConfidence: number;
  isHandwritten: boolean;
  documentType: string;
  classificationConfidence: number;
  textRegions: OcrTextRegion[];
  metrics: OcrPipelineMetrics;
}

export interface OcrStoredResult {
  documentId: string;
  extractedText: string | null;
  ocrLanguage: string | null;
  ocrConfidence: number | null;
  aiClassification: string | null;
  aiConfidence: number | null;
}

@Injectable({ providedIn: 'root' })
export class AiService {
  constructor(private readonly api: ApiService) {}

  preprocessFile(file: File): Observable<PreprocessResponse> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.api.post<PreprocessResponse>('/api/v1/documents/preprocess', formData);
  }

  runOcr(request: OcrRequest): Observable<OcrResponse> {
    return this.api.post<OcrResponse>('/api/v1/ai/ocr', request);
  }

  classify(request: ClassifyRequest): Observable<ClassifyResponse> {
    return this.api.post<ClassifyResponse>('/api/v1/ai/classify', request);
  }

  summarize(request: SummarizeRequest): Observable<SummarizeResponse> {
    return this.api.post<SummarizeResponse>('/api/v1/ai/summarize', request);
  }

  // ─── Step 3 OCR Pipeline ────────────────────────────────────────────────────

  runOcrPipeline(documentId: string, request?: OcrPipelineRequest): Observable<OcrPipelineResponse> {
    return this.api.post<OcrPipelineResponse>(`/api/v1/ai/ocr/process/${documentId}`, request ?? {});
  }

  getOcrResult(documentId: string): Observable<OcrStoredResult> {
    return this.api.get<OcrStoredResult>(`/api/v1/ai/ocr/result/${documentId}`);
  }

  getSummary(documentId: string): Observable<SummarizeResponse> {
    return this.api.get<SummarizeResponse>(`/api/v1/ai/summary/${documentId}`);
  }
}

