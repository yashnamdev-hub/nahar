import { Component, Input, Output, EventEmitter, ElementRef, ViewChild, ChangeDetectionStrategy } from '@angular/core';

import { FileSizePipe } from '@shared/pipes/file-size.pipe';

export interface UploadedFile {
  file: File;
  name: string;
  size: number;
  type: string;
  preview?: string;
}

@Component({
  selector: 'app-file-upload-zone',
  standalone: true,
  imports: [FileSizePipe],
  template: `
    <div
      class="upload-zone"
      [class.dragover]="isDragOver"
      [class.has-file]="selectedFiles.length > 0"
      (dragover)="onDragOver($event)"
      (dragleave)="onDragLeave($event)"
      (drop)="onDrop($event)"
      (click)="fileInput.click()">
    
      <input
        #fileInput
        type="file"
        class="file-input"
        [accept]="acceptedTypes"
        [multiple]="multiple"
        (change)="onFileSelected($event)" />
    
      @if (selectedFiles.length === 0) {
        <div class="upload-placeholder">
          <div class="upload-icon"><i class="fa-solid fa-folder-open" aria-hidden="true"></i></div>
          <p class="upload-text">
            Drag & drop files here, or <span class="upload-link">browse</span>
          </p>
          @if (acceptedTypes) {
            <p class="upload-hint">
              Accepted: {{ acceptedTypes }}
            </p>
          }
          @if (maxSizeBytes) {
            <p class="upload-hint">
              Max size: {{ maxSizeBytes | fileSize }}
            </p>
          }
        </div>
      }
    
      @if (selectedFiles.length > 0) {
        <div class="file-list">
          @for (f of selectedFiles; track f; let i = $index) {
            <div class="file-item">
              <div class="file-info">
                <span class="file-name">{{ f.name }}</span>
                <span class="file-size">{{ f.size | fileSize }}</span>
              </div>
              <button
                class="btn-remove"
                (click)="removeFile(i, $event)"
                title="Remove file">
                <i class="fa-solid fa-xmark" aria-hidden="true"></i>
              </button>
            </div>
          }
        </div>
      }
    </div>
    
    @if (errorMessage) {
      <p class="error-message">{{ errorMessage }}</p>
    }
    `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    .upload-zone {
      border: 2px dashed vars.$border-default;
      border-radius: vars.$radius-lg;
      padding: vars.$spacing-xl;
      text-align: center;
      cursor: pointer;
      transition: all 0.2s ease;
      background-color: vars.$bg-page;

      &:hover,
      &.dragover {
        border-color: vars.$accent-blue;
        background-color: rgba(59, 130, 246, 0.05);
      }

      &.has-file {
        border-style: solid;
        cursor: default;
        padding: vars.$spacing-md;
        text-align: left;
      }
    }

    .file-input {
      display: none;
    }

    .upload-placeholder {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: vars.$spacing-sm;
    }

    .upload-icon {
      font-size: 40px;
      opacity: 0.6;
    }

    .upload-text {
      font-size: 14px;
      color: vars.$text-secondary;
      margin: 0;
    }

    .upload-link {
      color: vars.$accent-blue;
      font-weight: 600;
      text-decoration: underline;
    }

    .upload-hint {
      font-size: 12px;
      color: vars.$text-muted;
      margin: 0;
    }

    .file-list {
      display: flex;
      flex-direction: column;
      gap: vars.$spacing-sm;
      width: 100%;
    }

    .file-item {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: vars.$spacing-sm vars.$spacing-md;
      background-color: vars.$bg-card;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
    }

    .file-info {
      display: flex;
      flex-direction: column;
      gap: 2px;
      overflow: hidden;
    }

    .file-name {
      font-size: 14px;
      font-weight: 500;
      color: vars.$text-primary;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }

    .file-size {
      font-size: 12px;
      color: vars.$text-muted;
    }

    .btn-remove {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 28px;
      height: 28px;
      border: none;
      border-radius: vars.$radius-full;
      background-color: vars.$status-rejected-bg;
      color: vars.$status-rejected;
      font-size: 18px;
      cursor: pointer;
      flex-shrink: 0;
      transition: background-color 0.15s ease;

      &:hover {
        background-color: rgba(239, 68, 68, 0.2);
      }
    }

    .error-message {
      margin-top: vars.$spacing-sm;
      font-size: 12px;
      color: vars.$status-rejected;
    }
  `],
})
export class FileUploadZoneComponent {
  @Input() acceptedTypes = '';
  @Input() multiple = false;
  @Input() maxSizeBytes: number | null = null;

  @Output() filesSelected = new EventEmitter<UploadedFile[]>();
  @Output() fileRemoved = new EventEmitter<number>();

  @ViewChild('fileInput') fileInput!: ElementRef<HTMLInputElement>;

  selectedFiles: UploadedFile[] = [];
  isDragOver = false;
  errorMessage = '';

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDragOver = true;
  }

  onDragLeave(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDragOver = false;
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDragOver = false;

    const files = event.dataTransfer?.files;
    if (files && files.length > 0) {
      this.processFiles(files);
    }
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files.length > 0) {
      this.processFiles(input.files);
      input.value = '';
    }
  }

  removeFile(index: number, event: Event): void {
    event.stopPropagation();
    this.selectedFiles.splice(index, 1);
    this.fileRemoved.emit(index);
    this.filesSelected.emit([...this.selectedFiles]);
  }

  private processFiles(fileList: FileList): void {
    this.errorMessage = '';
    const files = Array.from(fileList);
    const allowed = ['pdf', 'jpg', 'jpeg', 'tif', 'tiff'];

    for (const file of files) {
      const ext = file.name.split('.').pop()?.toLowerCase() ?? '';
      if (!allowed.includes(ext)) {
        this.errorMessage = `File "${file.name}" is not supported. Only PDF, JPG, JPEG, and TIFF files are accepted.`;
        continue;
      }

      if (this.maxSizeBytes && file.size > this.maxSizeBytes) {
        this.errorMessage = `File "${file.name}" exceeds the maximum allowed size.`;
        continue;
      }

      const uploadedFile: UploadedFile = {
        file,
        name: file.name,
        size: file.size,
        type: file.type,
      };

      if (this.multiple) {
        this.selectedFiles.push(uploadedFile);
      } else {
        this.selectedFiles = [uploadedFile];
      }
    }

    this.filesSelected.emit([...this.selectedFiles]);
  }
}
