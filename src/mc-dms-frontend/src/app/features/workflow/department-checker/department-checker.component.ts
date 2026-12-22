import { Component, OnInit, OnDestroy, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DomSanitizer, SafeResourceUrl, SafeUrl } from '@angular/platform-browser';
import { Dialog } from '@angular/cdk/dialog';
import { ApiService } from '../../../core/services/api.service';
import { DocumentsService, DocumentMetadataField, DocumentSummary, MasterLookupOption } from '../../documents/documents.service';
import { DocumentViewerDialogComponent, DocumentViewerDialogData } from '../../documents/viewer/document-viewer-dialog.component';
import { FileSizePipe } from '@shared/pipes/file-size.pipe';

export interface DeptCheckerDoc {
  documentId: number;
  title: string;
  filename: string;
  fileNumber?: string;
  fileSizeBytes: number;
  mimeType: string;
  storagePath: string;
  batchId?: number;
  batchNumber?: string;
  departmentId: number;
  departmentName?: string;
  categoryId?: number;
  categoryName?: string;
  zoneId?: number;
  zoneName?: string;
  wardId?: number;
  blockName?: string;
  expectedPageCount: number;
  scannedPageCount: number;
  digitizationStatus: string;
  assignedCheckerId?: number;
  scannedByUserId: number;
  scannedByUserName?: string;
  scannedAt: string;
  claimedAt?: string;
}

export interface CheckerAssignedBlock {
  wardId: number;
  wardName: string;
  wardNumber: number;
  zoneId: number;
  zoneName: string;
  assignedAt: string;
  pendingDocumentCount: number;
}

export interface PagedDeptCheckerResponse {
  items: DeptCheckerDoc[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

@Component({
  selector: 'app-department-checker',
  standalone: true,
  imports: [CommonModule, FormsModule, FileSizePipe],
  template: `
    <div class="checker-container">
      <!-- Header -->
      <header class="page-header">
        <div class="header-content">
          <h1><i class="fa-solid fa-stamp text-blue"></i> My Assigned Documents (Zonal Block QC)</h1>
          <p>Documents in your Zone Admin–assigned Blocks appear here automatically across all Departments/Branches and Categories.</p>
        </div>
        <button class="btn btn-outline" (click)="refreshAll()">
          <i class="fa-solid fa-rotate"></i> Refresh Queue
        </button>
      </header>

      <!-- Assigned Blocks Strip -->
      <div class="blocks-strip">
        <span class="strip-label"><i class="fa-solid fa-cubes"></i> Assigned Blocks:</span>
        @if (myBlocks().length === 0 && !loadingBlocks()) {
          <span class="no-blocks-badge">
            <i class="fa-solid fa-circle-info"></i> No blocks assigned yet — contact your Zone Admin.
          </span>
        } @else {
          <button
            class="block-chip"
            [class.active]="selectedWardId() === null"
            (click)="selectBlockChip(null)"
          >
            All Blocks ({{ totalAssignedPendingCount() }})
          </button>
          @for (blk of myBlocks(); track blk.wardId) {
            <button
              class="block-chip"
              [class.active]="selectedWardId() === blk.wardId"
              (click)="selectBlockChip(blk.wardId)"
            >
              <span>{{ blk.wardName }}</span>
              <small>{{ blk.pendingDocumentCount }}</small>
            </button>
          }
        }
      </div>

      <!-- Branch / Category / Block / Search Filters -->
      <div class="filters-bar">
        <select
          class="filter-select"
          [ngModel]="selectedDepartmentId()"
          (ngModelChange)="onDepartmentChange($event)"
          aria-label="Filter by Department or Branch"
        >
          <option [ngValue]="null">All Branches / Departments</option>
          @for (dept of departments(); track dept.id) {
            <option [ngValue]="dept.id">{{ dept.name }}</option>
          }
        </select>

        <select
          class="filter-select"
          [ngModel]="selectedCategoryId()"
          (ngModelChange)="onCategoryChange($event)"
          aria-label="Filter by Category"
        >
          <option [ngValue]="null">All Categories</option>
          @for (cat of filteredCategories(); track cat.id) {
            <option [ngValue]="cat.id">{{ cat.name }}</option>
          }
        </select>

        <select
          class="filter-select"
          [ngModel]="selectedWardId()"
          (ngModelChange)="selectBlockChip($event)"
          aria-label="Filter by Block"
        >
          <option [ngValue]="null">All Assigned Blocks</option>
          @for (blk of myBlocks(); track blk.wardId) {
            <option [ngValue]="blk.wardId">{{ blk.wardName }} ({{ blk.zoneName }})</option>
          }
        </select>

        <div class="search-box">
          <i class="fa-solid fa-magnifying-glass search-icon"></i>
          <input
            type="text"
            maxlength="100"
            placeholder="Search by document title, file #, file name, or batch #..."
            [(ngModel)]="searchQuery"
            (keyup.enter)="onSearch()" />
        </div>

        <button class="btn btn-primary" (click)="onSearch()">
          <i class="fa-solid fa-filter"></i> Filter
        </button>

        @if (hasActiveFilters()) {
          <button class="btn btn-outline" (click)="resetFilters()" title="Reset all filters">
            <i class="fa-solid fa-xmark"></i> Reset
          </button>
        }
      </div>

      <!-- Loading State -->
      @if (loading()) {
        <div class="loading-state">
          <i class="fa-solid fa-circle-notch fa-spin"></i>
          <p>Loading assigned verification queue...</p>
        </div>
      }

      <!-- Error State -->
      @if (errorMessage()) {
        <div class="alert alert-danger">
          <i class="fa-solid fa-triangle-exclamation"></i>
          {{ errorMessage() }}
        </div>
      }

      <!-- Main Queue Table -->
      @if (!loading() && assignedDocs().length > 0) {
        <div class="table-card">
          <div class="table-responsive">
            <table class="data-table">
            <thead>
              <tr>
                <th>Doc ID</th>
                <th>Document Name</th>
                <th>Block / Zone</th>
                <th>Branch / Department & Category</th>
                <th>Scanned By</th>
                <th>Submitted / Claimed</th>
                <th>Pages</th>
                <th>Status</th>
                <th class="text-right">Action</th>
              </tr>
            </thead>
            <tbody>
              @for (doc of assignedDocs(); track doc.documentId) {
                <tr>
                  <td>
                    <span class="badge badge-id">#{{ doc.documentId }}</span>
                    @if (doc.fileNumber) {
                      <div class="file-num-sub">{{ doc.fileNumber }}</div>
                    }
                  </td>
                  <td>
                    <div class="doc-title-cell">
                      <span class="doc-title" (click)="openReviewModal(doc, 'Approve')">{{ doc.title || doc.filename }}</span>
                      <small class="doc-filename">{{ doc.filename }} ({{ doc.fileSizeBytes | fileSize }})</small>
                    </div>
                  </td>
                  <td>
                    @if (doc.blockName) {
                      <span class="block-badge">{{ doc.blockName }}</span>
                      @if (doc.zoneName) {
                        <div class="zone-sub">{{ doc.zoneName }}</div>
                      }
                    } @else {
                      <span class="zone-sub">Unassigned</span>
                    }
                  </td>
                  <td>
                    <span class="dept-badge">{{ doc.departmentName || 'General' }}</span>
                    @if (doc.categoryName) {
                      <div class="cat-sub">{{ doc.categoryName }}</div>
                    }
                  </td>
                  <td>{{ doc.scannedByUserName || 'Scanning Operator' }}</td>
                  <td>{{ doc.claimedAt || doc.scannedAt | date:'mediumDate' }}</td>
                  <td>
                    <span class="page-count">
                      <i class="fa-solid fa-file-lines"></i> {{ doc.scannedPageCount || doc.expectedPageCount || 1 }} pages
                    </span>
                  </td>
                  <td>
                    <span class="status-chip under-review">
                      <i class="fa-solid fa-clock-rotate-left"></i> {{ doc.digitizationStatus || 'Pending Dept Check' }}
                    </span>
                  </td>
                  <td class="text-right">
                    <div class="action-buttons">
                      <button class="btn btn-sm btn-outline" (click)="previewDocument(doc)" title="Quick View Document">
                        <i class="fa-solid fa-eye"></i> View
                      </button>
                      <button class="btn btn-sm btn-primary" (click)="openReviewModal(doc, 'Approve')" title="Select & Validate">
                        <i class="fa-solid fa-magnifying-glass-chart"></i> Select & Validate
                      </button>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
          </div>

          <div class="pagination-bar">
            <span class="pagination-info">
              Showing page <strong>{{ page() }}</strong> of <strong>{{ totalPages() }}</strong> ({{ totalCount() }} total documents)
            </span>
            <div class="pagination-btns">
              <button class="btn btn-sm btn-outline" [disabled]="page() <= 1" (click)="goToPage(page() - 1)">
                <i class="fa-solid fa-chevron-left"></i> Prev
              </button>
              <button class="btn btn-sm btn-outline" [disabled]="page() >= totalPages()" (click)="goToPage(page() + 1)">
                Next <i class="fa-solid fa-chevron-right"></i>
              </button>
            </div>
          </div>
        </div>
      }

      <!-- Empty State -->
      @if (!loading() && assignedDocs().length === 0) {
        <div class="empty-state">
          <i class="fa-solid fa-clipboard-check empty-icon"></i>
          @if (myBlocks().length === 0) {
            <h3>No Blocks Assigned Yet</h3>
            <p>Your Zone Admin has not assigned any Blocks to your account yet. Once Blocks are assigned, matching documents will appear here automatically.</p>
          } @else {
            <h3>No Pending Verifications Found</h3>
            <p>No pending documents match your current filters across your assigned Block(s).</p>
          }
        </div>
      }

      <!-- Executive Side-by-Side Review & Verification Modal -->
      @if (showReviewModal() && selectedDoc()) {
        <div class="modal-backdrop">
          <div class="modal-inspection-workspace">
            <!-- Modal Workspace Header -->
            <div class="inspection-header">
              <div class="header-left">
                <div class="doc-badge">Document #{{ selectedDoc()?.documentId }}</div>
                <h2 class="doc-headline">{{ selectedDoc()?.title || selectedDoc()?.filename }}</h2>
                <span class="dept-tag">{{ selectedDoc()?.departmentName || 'General' }}</span>
              </div>
              <div class="header-right">
                <button class="btn btn-outline btn-sm" (click)="previewDocument(selectedDoc()!)" title="Open Fullscreen Viewer">
                  <i class="fa-solid fa-up-right-from-square"></i> Full Dialog Viewer
                </button>
                <button class="close-btn" (click)="closeReviewModal()" title="Close Inspection">&times;</button>
              </div>
            </div>

            <!-- Modal Workspace Body (Dual Pane) -->
            <div class="inspection-body">
              <!-- Left Pane: Live Document Preview Canvas -->
              <div class="preview-pane">
                <div class="preview-toolbar">
                  <div class="toolbar-left">
                    <span class="toolbar-label">
                      <i class="fa-solid fa-file-lines"></i> Scanned Document Preview
                    </span>
                    @if (previewType() === 'image') {
                      <span class="zoom-badge">{{ zoomLevel() }}%</span>
                    }
                  </div>
                  <div class="toolbar-actions">
                    @if (previewType() === 'image') {
                      <button class="btn-icon" (click)="zoomIn()" title="Zoom In">
                        <i class="fa-solid fa-magnifying-glass-plus"></i>
                      </button>
                      <button class="btn-icon" (click)="zoomOut()" title="Zoom Out">
                        <i class="fa-solid fa-magnifying-glass-minus"></i>
                      </button>
                      <button class="btn-icon" (click)="rotateRight()" title="Rotate 90°">
                        <i class="fa-solid fa-rotate-right"></i>
                      </button>
                      <button class="btn-icon" (click)="resetZoom()" title="Reset Zoom/Rotation">
                        <i class="fa-solid fa-arrows-rotate"></i>
                      </button>
                    }
                    <button class="btn-icon" (click)="downloadCurrentDocument()" title="Download Original">
                      <i class="fa-solid fa-download"></i>
                    </button>
                  </div>
                </div>

                <div class="preview-canvas">
                  @if (loadingPreview()) {
                    <div class="preview-loader">
                      <i class="fa-solid fa-circle-notch fa-spin"></i>
                      <p>Loading authenticated document stream...</p>
                    </div>
                  } @else if (previewError()) {
                    <div class="preview-fallback">
                      <i class="fa-solid fa-file-circle-exclamation fallback-icon"></i>
                      <h3>Direct Preview Unavailable</h3>
                      <p>{{ previewError() }}</p>
                      <div class="fallback-actions">
                        <button class="btn btn-primary btn-sm" (click)="previewDocument(selectedDoc()!)">
                          <i class="fa-solid fa-eye"></i> Open in Document Viewer
                        </button>
                        <button class="btn btn-outline btn-sm" (click)="downloadCurrentDocument()">
                          <i class="fa-solid fa-download"></i> Download File
                        </button>
                      </div>
                    </div>
                  } @else if (previewType() === 'pdf') {
                    <iframe
                      [src]="safePdfUrl()"
                      class="pdf-iframe"
                      title="Department Document PDF Viewer"
                    ></iframe>
                  } @else if (previewType() === 'image') {
                    <div class="image-container">
                      <img
                        [src]="safeImageUrl()"
                        [style.transform]="'scale(' + (zoomLevel() / 100) + ') rotate(' + rotationAngle() + 'deg)'"
                        alt="Scanned Document Image"
                        class="preview-img"
                      />
                    </div>
                  } @else if (previewType() === 'text') {
                    <pre class="text-preview-box">{{ textContent() }}</pre>
                  } @else {
                    <div class="preview-fallback">
                      <i class="fa-solid fa-file-arrow-down fallback-icon"></i>
                      <h3>Binary Document File</h3>
                      <p>Inline viewer not supported for this file type. Please use download or external viewer.</p>
                      <button class="btn btn-primary btn-sm" (click)="downloadCurrentDocument()">
                        <i class="fa-solid fa-download"></i> Download {{ selectedDoc()?.filename }}
                      </button>
                    </div>
                  }
                </div>
              </div>

              <!-- Right Pane: Metadata & QC Verification Sidebar -->
              <div class="inspection-pane">
                <!-- Card 1: Core Document Index -->
                <div class="card-section">
                  <h4 class="section-title">
                    <i class="fa-solid fa-circle-info text-primary"></i> Core Document Index
                  </h4>
                  <div class="info-grid">
                    <div class="info-item">
                      <span class="info-key">File Name</span>
                      <span class="info-val text-break">{{ selectedDoc()?.filename }}</span>
                    </div>
                    <div class="info-item">
                      <span class="info-key">File Size</span>
                      <span class="info-val">{{ selectedDoc()?.fileSizeBytes | fileSize }}</span>
                    </div>
                    <div class="info-item">
                      <span class="info-key">Department</span>
                      <span class="info-val">{{ selectedDoc()?.departmentName || 'General' }}</span>
                    </div>
                    <div class="info-item">
                      <span class="info-key">Batch #</span>
                      <span class="info-val">{{ selectedDoc()?.batchNumber || 'N/A' }}</span>
                    </div>
                    <div class="info-item">
                      <span class="info-key">Scanned By</span>
                      <span class="info-val">{{ selectedDoc()?.scannedByUserName || 'Scanning Operator' }}</span>
                    </div>
                    <div class="info-item">
                      <span class="info-key">Scanned Date</span>
                      <span class="info-val">{{ selectedDoc()?.scannedAt | date:'mediumDate' }}</span>
                    </div>
                    @if (selectedDocSummary()?.fileNumber) {
                      <div class="info-item full-width">
                        <span class="info-key">File Number</span>
                        <span class="info-val file-num-val">{{ selectedDocSummary()?.fileNumber }}</span>
                      </div>
                    }
                  </div>
                </div>

                <!-- Card 2: Dynamic Category Metadata -->
                <div class="card-section">
                  <div class="section-header-row">
                    <h4 class="section-title">
                      <i class="fa-solid fa-tags text-indigo"></i> Category Metadata (Maker Submissions)
                    </h4>
                    <span class="badge-count">{{ metadataFields().length }} fields</span>
                  </div>

                  @if (loadingMetadata()) {
                    <div class="metadata-loader">
                      <i class="fa-solid fa-circle-notch fa-spin"></i>
                      <span>Loading dynamic category metadata...</span>
                    </div>
                  } @else if (metadataFields().length === 0) {
                    <div class="empty-metadata-box">
                      <i class="fa-regular fa-folder-open text-muted"></i>
                      <p>No category-specific dynamic metadata fields registered for this document.</p>
                    </div>
                  } @else {
                    <div class="metadata-table-wrapper">
                      <table class="metadata-table">
                        <thead>
                          <tr>
                            <th>Field Label</th>
                            <th>Entered Value</th>
                          </tr>
                        </thead>
                        <tbody>
                          @for (field of metadataFields(); track field.metadataFieldId) {
                            <tr>
                              <td class="field-label-cell">
                                <span class="field-name">{{ field.fieldLabel }}</span>
                                @if (field.isRequired) {
                                  <span class="required-star" title="Mandatory Field">*</span>
                                }
                                <small class="field-type-tag">{{ field.dataType }}</small>
                              </td>
                              <td class="field-value-cell">
                                @if (field.currentValue !== null && field.currentValue !== undefined && field.currentValue !== '') {
                                  @if (field.dataType === 'boolean') {
                                    <span class="badge" [class.badge-success]="field.currentValue === 'true'" [class.badge-secondary]="field.currentValue !== 'true'">
                                      {{ field.currentValue === 'true' ? 'YES' : 'NO' }}
                                    </span>
                                  } @else if (field.dataType === 'date') {
                                    <span class="meta-val date-val">
                                      <i class="fa-regular fa-calendar"></i> {{ field.currentValue }}
                                    </span>
                                  } @else {
                                    <span class="meta-val">{{ field.currentValue }}</span>
                                  }
                                } @else {
                                  <span class="text-muted fst-italic">-- Not Provided --</span>
                                }
                              </td>
                            </tr>
                          }
                        </tbody>
                      </table>
                    </div>
                  }
                </div>

                <!-- Card 3: Verification Action & Decision Selection -->
                <div class="card-section decision-card">
                  <h4 class="section-title">
                    <i class="fa-solid fa-gavel text-primary"></i> Level-2 Department Decision
                  </h4>

                  <div class="decision-radios-triple">
                    <label class="radio-option approve" [class.selected]="selectedAction() === 'Approve'">
                      <input type="radio" name="deptAction" [value]="'Approve'" [ngModel]="selectedAction()" (ngModelChange)="selectedAction.set($event)" />
                      <div class="radio-content">
                        <i class="fa-solid fa-circle-check radio-icon"></i>
                        <div>
                          <div class="radio-title">Approve Document</div>
                          <div class="radio-desc">Mark Level-2 verification complete</div>
                        </div>
                      </div>
                    </label>

                    <label class="radio-option sendback" [class.selected]="selectedAction() === 'SendBack'">
                      <input type="radio" name="deptAction" [value]="'SendBack'" [ngModel]="selectedAction()" (ngModelChange)="selectedAction.set($event)" />
                      <div class="radio-content">
                        <i class="fa-solid fa-reply radio-icon"></i>
                        <div>
                          <div class="radio-title">Send Back to Agency</div>
                          <div class="radio-desc">Return to Agency Checker for correction</div>
                        </div>
                      </div>
                    </label>

                    <label class="radio-option reject" [class.selected]="selectedAction() === 'Reject'">
                      <input type="radio" name="deptAction" [value]="'Reject'" [ngModel]="selectedAction()" (ngModelChange)="selectedAction.set($event)" />
                      <div class="radio-content">
                        <i class="fa-solid fa-rotate-left radio-icon"></i>
                        <div>
                          <div class="radio-title">Revert Document</div>
                          <div class="radio-desc">Revert scanned document to maker for correction</div>
                        </div>
                      </div>
                    </label>
                  </div>

                  <!-- Decision Info Banners -->
                  @if (selectedAction() === 'Approve') {
                    <div class="info-note">
                      <i class="fa-solid fa-circle-check"></i>
                      <span><strong>Final Approval:</strong> Approving certifies that both document images and dynamic metadata meet Nahar Developers standards.</span>
                    </div>
                  } @else if (selectedAction() === 'SendBack') {
                    <div class="warning-note">
                      <i class="fa-solid fa-triangle-exclamation"></i>
                      <span><strong>Send Back:</strong> The document will revert to <strong>Pending Agency Check</strong> status for re-verification.</span>
                    </div>
                  } @else {
                    <div class="danger-note">
                      <i class="fa-solid fa-rotate-left"></i>
                      <span><strong>Revert:</strong> Document will be reverted to the scanning team. Mandatory reversion reason must be specified below.</span>
                    </div>
                  }

                  <!-- Remarks Input -->
                  <div class="form-group mt-3">
                    <label class="form-label">
                      <strong>Audit Notes / Remarks:</strong>
                      @if (selectedAction() !== 'Approve') {
                        <span class="text-danger">* (Mandatory)</span>
                      } @else {
                        <span class="text-muted">(Optional)</span>
                      }
                    </label>
                    <textarea
                      class="form-control"
                      rows="3"
                      maxlength="1000"
                      [placeholder]="remarksPlaceholder()"
                      [(ngModel)]="reviewRemarks"></textarea>
                  </div>
                </div>

                <!-- Footer Actions -->
                <div class="workspace-footer">
                  <button class="btn btn-outline" (click)="closeReviewModal()" [disabled]="submitting()">Cancel</button>
                  <button
                    class="btn"
                    [ngClass]="submitButtonClass()"
                    (click)="submitReview()"
                    [disabled]="isSubmitDisabled() || submitting()">
                    @if (submitting()) {
                      <i class="fa-solid fa-circle-notch fa-spin"></i> Processing...
                    } @else if (selectedAction() === 'Approve') {
                      <i class="fa-solid fa-check-double"></i> Confirm Final Approval
                    } @else if (selectedAction() === 'SendBack') {
                      <i class="fa-solid fa-reply"></i> Confirm Send Back
                    } @else {
                      <i class="fa-solid fa-rotate-left"></i> Confirm Revert
                    }
                  </button>
                </div>
              </div>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .checker-container {
      padding: 1.5rem;
      max-width: 1550px;
      margin: 0 auto;
    }

    .page-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-bottom: 1.5rem;

      h1 {
        font-size: 1.6rem;
        font-weight: 700;
        color: #0f172a;
        display: flex;
        align-items: center;
        gap: 0.6rem;
        margin: 0 0 0.35rem 0;

        i {
          color: #2563eb;
        }
      }

      p {
        color: #64748b;
        margin: 0;
        font-size: 0.9rem;
      }
    }

    .blocks-strip {
      display: flex;
      align-items: center;
      flex-wrap: wrap;
      gap: 0.5rem;
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 10px;
      padding: 0.75rem 1rem;
      margin-bottom: 1rem;

      .strip-label {
        font-size: 0.82rem;
        font-weight: 700;
        color: #334155;
        display: inline-flex;
        align-items: center;
        gap: 0.4rem;
        margin-right: 0.25rem;
        i { color: #2563eb; }
      }

      .no-blocks-badge {
        font-size: 0.82rem;
        color: #b45309;
        background: #fffbeb;
        border: 1px solid #fde68a;
        padding: 0.25rem 0.65rem;
        border-radius: 6px;
      }

      .block-chip {
        display: inline-flex;
        align-items: center;
        gap: 0.45rem;
        padding: 0.3rem 0.75rem;
        border-radius: 9999px;
        border: 1px solid #cbd5e1;
        background: #f8fafc;
        color: #334155;
        font-size: 0.8rem;
        font-weight: 600;
        cursor: pointer;
        transition: all 0.15s;

        small {
          background: #e2e8f0;
          color: #1e293b;
          border-radius: 9999px;
          padding: 0.05rem 0.45rem;
          font-size: 0.72rem;
        }

        &:hover {
          border-color: #2563eb;
          color: #1d4ed8;
        }

        &.active {
          background: #2563eb;
          border-color: #2563eb;
          color: #ffffff;

          small {
            background: rgba(255, 255, 255, 0.22);
            color: #ffffff;
          }
        }
      }
    }

    .filters-bar {
      display: flex;
      gap: 0.75rem;
      margin-bottom: 1.25rem;
      flex-wrap: wrap;

      .filter-select {
        min-width: 190px;
        padding: 0.6rem 0.8rem;
        border: 1px solid #cbd5e1;
        border-radius: 8px;
        font-size: 0.85rem;
        background: #ffffff;
        color: #1e293b;
        outline: none;

        &:focus {
          border-color: #2563eb;
          box-shadow: 0 0 0 3px rgba(37, 99, 235, 0.1);
        }
      }

      .search-box {
        position: relative;
        flex: 1;
        min-width: 240px;

        .search-icon {
          position: absolute;
          left: 0.85rem;
          top: 50%;
          transform: translateY(-50%);
          color: #94a3b8;
        }

        input {
          width: 100%;
          padding: 0.65rem 1rem 0.65rem 2.25rem;
          border: 1px solid #cbd5e1;
          border-radius: 8px;
          font-size: 0.875rem;
          outline: none;
          box-sizing: border-box;
          transition: border-color 0.2s;

          &:focus {
            border-color: #2563eb;
            box-shadow: 0 0 0 3px rgba(37, 99, 235, 0.1);
          }
        }
      }
    }

    .block-badge {
      display: inline-block;
      padding: 0.2rem 0.55rem;
      border-radius: 6px;
      font-size: 0.78rem;
      font-weight: 600;
      background: #eef2ff;
      color: #3730a3;
      border: 1px solid #c7d2fe;
    }

    .zone-sub, .cat-sub, .file-num-sub {
      font-size: 0.74rem;
      color: #64748b;
      margin-top: 0.18rem;
    }

    .pagination-bar {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding: 0.85rem 1rem;
      border-top: 1px solid #e2e8f0;
      background: #f8fafc;
      font-size: 0.84rem;
      color: #475569;

      .pagination-btns {
        display: flex;
        gap: 0.5rem;
      }
    }

    .table-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      overflow: hidden;
      box-shadow: 0 4px 12px rgba(0, 0, 0, 0.03);
    }

    .table-responsive {
      width: 100%;
      overflow-x: auto;
      -webkit-overflow-scrolling: touch;
    }

    .data-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 0.875rem;

      th {
        background: #f8fafc;
        padding: 0.85rem 1rem;
        text-align: left;
        font-weight: 600;
        color: #475569;
        font-size: 0.8rem;
        text-transform: uppercase;
        letter-spacing: 0.5px;
        border-bottom: 2px solid #e2e8f0;
      }

      td {
        padding: 0.95rem 1rem;
        border-bottom: 1px solid #f1f5f9;
        vertical-align: middle;
        color: #334155;
      }

      tbody tr:hover {
        background: #f8fafc;
      }
    }

    .doc-title-cell {
      display: flex;
      flex-direction: column;

      .doc-title {
        font-weight: 600;
        color: #0f172a;
        cursor: pointer;

        &:hover {
          color: #2563eb;
          text-decoration: underline;
        }
      }

      .doc-filename {
        color: #64748b;
        font-size: 0.75rem;
        margin-top: 0.15rem;
      }
    }

    .badge {
      display: inline-block;
      padding: 0.2rem 0.5rem;
      border-radius: 6px;
      font-size: 0.75rem;
      font-weight: 600;

      &.badge-id {
        background: #f1f5f9;
        color: #475569;
      }

      &.badge-batch {
        background: #ede9fe;
        color: #6d28d9;
      }

      &.badge-success {
        background: #dcfce7;
        color: #166534;
      }

      &.badge-secondary {
        background: #f1f5f9;
        color: #475569;
      }
    }

    .dept-badge {
      display: inline-block;
      padding: 0.25rem 0.6rem;
      border-radius: 6px;
      font-size: 0.8rem;
      font-weight: 500;
      background: #f0fdf4;
      color: #166534;
      border: 1px solid #bbf7d0;
    }

    .status-chip {
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
      padding: 0.25rem 0.65rem;
      border-radius: 9999px;
      font-size: 0.75rem;
      font-weight: 600;

      &.under-review {
        background: #eff6ff;
        color: #1d4ed8;
        border: 1px solid #bfdbfe;
      }
    }

    .page-count {
      color: #64748b;
      font-size: 0.8rem;
    }

    .action-buttons {
      display: flex;
      gap: 0.5rem;
      align-items: center;
      justify-content: flex-end;
    }

    .btn {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
      padding: 0.5rem 1rem;
      border-radius: 8px;
      font-size: 0.85rem;
      font-weight: 600;
      cursor: pointer;
      border: 1px solid transparent;
      transition: all 0.15s ease-in-out;

      &:disabled {
        opacity: 0.6;
        cursor: not-allowed;
      }

      &.btn-primary {
        background: #2563eb;
        color: #ffffff;
        &:hover:not(:disabled) { background: #1d4ed8; }
      }

      &.btn-outline {
        background: #ffffff;
        border: 1px solid #cbd5e1;
        color: #334155;
        &:hover:not(:disabled) { background: #f8fafc; border-color: #94a3b8; }
      }

      &.btn-approve {
        background: #16a34a;
        color: #ffffff;
        &:hover:not(:disabled) { background: #15803d; }
      }

      &.btn-sendback {
        background: #d97706;
        color: #ffffff;
        &:hover:not(:disabled) { background: #b45309; }
      }

      &.btn-reject {
        background: #dc2626;
        color: #ffffff;
        &:hover:not(:disabled) { background: #b91c1c; }
      }

      &.btn-sm {
        padding: 0.35rem 0.75rem;
        font-size: 0.8rem;
      }
    }

    .loading-state, .empty-state {
      text-align: center;
      padding: 3.5rem 1rem;
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      color: #64748b;

      i {
        font-size: 2.5rem;
        margin-bottom: 0.75rem;
        color: #94a3b8;
      }

      .empty-icon {
        color: #10b981;
      }

      h3 {
        color: #1e293b;
        margin-bottom: 0.35rem;
      }
    }

    // ==========================================
    // Executive Inspection Workspace (Dual-Pane)
    // ==========================================
    .modal-backdrop {
      position: fixed;
      inset: 0;
      width: 100vw;
      height: 100vh;
      background: rgba(15, 23, 42, 0.75);
      backdrop-filter: blur(5px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1050;
      padding: 1.5rem;
    }

    .modal-inspection-workspace {
      background: #ffffff;
      width: 96vw;
      max-width: 1650px;
      height: 94vh;
      border-radius: 14px;
      box-shadow: 0 25px 50px -12px rgba(0, 0, 0, 0.25);
      display: flex;
      flex-direction: column;
      overflow: hidden;

      .inspection-header {
        background: #ffffff;
        border-bottom: 1px solid #e2e8f0;
        padding: 0.85rem 1.5rem;
        display: flex;
        justify-content: space-between;
        align-items: center;
        flex-shrink: 0;

        .header-left {
          display: flex;
          align-items: center;
          gap: 0.75rem;
          overflow: hidden;

          .doc-badge {
            background: #eff6ff;
            color: #1d4ed8;
            font-weight: 700;
            font-size: 0.85rem;
            padding: 0.25rem 0.65rem;
            border-radius: 6px;
            border: 1px solid #bfdbfe;
            white-space: nowrap;
          }

          .doc-headline {
            margin: 0;
            font-size: 1.15rem;
            font-weight: 700;
            color: #0f172a;
            white-space: nowrap;
            overflow: hidden;
            text-overflow: ellipsis;
          }

          .dept-tag {
            background: #f1f5f9;
            color: #475569;
            font-size: 0.8rem;
            padding: 0.2rem 0.5rem;
            border-radius: 4px;
            font-weight: 500;
            white-space: nowrap;
          }
        }

        .header-right {
          display: flex;
          align-items: center;
          gap: 0.75rem;

          .close-btn {
            background: transparent;
            border: none;
            font-size: 1.6rem;
            cursor: pointer;
            color: #94a3b8;
            line-height: 1;
            padding: 0.2rem;
            transition: color 0.15s;

            &:hover {
              color: #ef4444;
            }
          }
        }
      }

      .inspection-body {
        flex: 1;
        display: flex;
        overflow: hidden;
        background: #f8fafc;

        // LEFT COLUMN: Viewer Canvas
        .preview-pane {
          flex: 1.2;
          display: flex;
          flex-direction: column;
          border-right: 1px solid #e2e8f0;
          background: #0f172a;
          overflow: hidden;

          .preview-toolbar {
            background: #1e293b;
            border-bottom: 1px solid #334155;
            padding: 0.5rem 1rem;
            display: flex;
            justify-content: space-between;
            align-items: center;
            color: #f8fafc;
            flex-shrink: 0;

            .toolbar-left {
              display: flex;
              align-items: center;
              gap: 0.75rem;

              .toolbar-label {
                font-size: 0.85rem;
                font-weight: 600;
                display: flex;
                align-items: center;
                gap: 0.4rem;
                color: #cbd5e1;
              }

              .zoom-badge {
                background: #334155;
                color: #38bdf8;
                font-size: 0.75rem;
                padding: 0.15rem 0.45rem;
                border-radius: 4px;
                font-weight: 600;
              }
            }

            .toolbar-actions {
              display: flex;
              align-items: center;
              gap: 0.4rem;

              .btn-icon {
                background: #334155;
                border: 1px solid #475569;
                color: #f1f5f9;
                border-radius: 6px;
                width: 32px;
                height: 32px;
                display: flex;
                align-items: center;
                justify-content: center;
                font-size: 0.85rem;
                cursor: pointer;
                transition: all 0.15s;

                &:hover {
                  background: #2563eb;
                  border-color: #3b82f6;
                }
              }
            }
          }

          .preview-canvas {
            flex: 1;
            overflow: auto;
            display: flex;
            align-items: center;
            justify-content: center;
            position: relative;
            padding: 1rem;

            .pdf-iframe {
              width: 100%;
              height: 100%;
              border: none;
              background: #ffffff;
              border-radius: 6px;
            }

            .image-container {
              display: flex;
              align-items: center;
              justify-content: center;
              width: 100%;
              height: 100%;
              overflow: auto;

              .preview-img {
                max-width: 100%;
                max-height: 100%;
                object-fit: contain;
                transition: transform 0.2s ease-out;
                box-shadow: 0 10px 25px rgba(0, 0, 0, 0.5);
                border-radius: 4px;
                background: #ffffff;
              }
            }

            .text-preview-box {
              width: 100%;
              height: 100%;
              background: #1e293b;
              color: #e2e8f0;
              padding: 1rem;
              font-family: monospace;
              font-size: 0.85rem;
              overflow: auto;
              white-space: pre-wrap;
              border-radius: 6px;
            }

            .preview-loader, .preview-fallback {
              text-align: center;
              color: #94a3b8;
              padding: 2rem;

              i {
                font-size: 2.5rem;
                color: #38bdf8;
                margin-bottom: 0.75rem;
              }

              .fallback-icon {
                font-size: 3rem;
                color: #f59e0b;
              }

              h3 {
                color: #f8fafc;
                margin: 0.5rem 0;
                font-size: 1.15rem;
              }

              p {
                font-size: 0.85rem;
                max-width: 380px;
                margin: 0.5rem auto 1rem;
                line-height: 1.4;
              }

              .fallback-actions {
                display: flex;
                gap: 0.5rem;
                justify-content: center;
              }
            }
          }
        }

        // RIGHT COLUMN: Metadata & Verification Sidebar
        .inspection-pane {
          flex: 1;
          overflow-y: auto;
          padding: 1.5rem;
          display: flex;
          flex-direction: column;
          gap: 1.25rem;

          .card-section {
            background: #ffffff;
            border: 1px solid #e2e8f0;
            border-radius: 10px;
            padding: 1.2rem;
            box-shadow: 0 1px 3px rgba(0, 0, 0, 0.04);

            .section-header-row {
              display: flex;
              justify-content: space-between;
              align-items: center;
              margin-bottom: 0.85rem;
            }

            .section-title {
              font-size: 0.95rem;
              font-weight: 700;
              color: #1e293b;
              margin: 0 0 0.85rem 0;
              display: flex;
              align-items: center;
              gap: 0.5rem;
            }

            .badge-count {
              background: #f1f5f9;
              color: #475569;
              font-size: 0.75rem;
              padding: 0.15rem 0.5rem;
              border-radius: 12px;
              font-weight: 600;
            }
          }

          // Core Details Grid
          .info-grid {
            display: grid;
            grid-template-columns: repeat(2, 1fr);
            gap: 0.75rem 1rem;

            .info-item {
              display: flex;
              flex-direction: column;

              &.full-width {
                grid-column: span 2;
              }

              .info-key {
                font-size: 0.75rem;
                color: #64748b;
                text-transform: uppercase;
                letter-spacing: 0.4px;
                font-weight: 600;
              }

              .info-val {
                font-size: 0.875rem;
                color: #0f172a;
                font-weight: 600;
                margin-top: 0.15rem;

                &.file-num-val {
                  color: #2563eb;
                  font-family: monospace;
                  font-size: 0.95rem;
                }
              }
            }
          }

          // Dynamic Metadata Table
          .metadata-loader {
            display: flex;
            align-items: center;
            gap: 0.5rem;
            padding: 1rem;
            color: #64748b;
            font-size: 0.85rem;
          }

          .empty-metadata-box {
            text-align: center;
            padding: 1.25rem;
            color: #64748b;
            font-size: 0.85rem;

            i {
              font-size: 1.75rem;
              margin-bottom: 0.5rem;
              display: block;
            }

            p {
              margin: 0;
            }
          }

          .metadata-table-wrapper {
            border: 1px solid #e2e8f0;
            border-radius: 8px;
            overflow: hidden;

            .metadata-table {
              width: 100%;
              border-collapse: collapse;
              font-size: 0.85rem;

              th {
                background: #f8fafc;
                padding: 0.55rem 0.85rem;
                font-size: 0.75rem;
                text-transform: uppercase;
                letter-spacing: 0.5px;
                color: #475569;
                font-weight: 600;
                border-bottom: 1px solid #e2e8f0;
              }

              td {
                padding: 0.65rem 0.85rem;
                border-bottom: 1px solid #f1f5f9;
                vertical-align: middle;
              }

              .field-label-cell {
                width: 45%;
                font-weight: 600;
                color: #334155;

                .field-name {
                  display: inline-block;
                }

                .required-star {
                  color: #ef4444;
                  margin-left: 2px;
                  font-weight: bold;
                }

                .field-type-tag {
                  display: block;
                  font-size: 0.7rem;
                  color: #94a3b8;
                  text-transform: uppercase;
                  font-weight: 500;
                  margin-top: 0.1rem;
                }
              }

              .field-value-cell {
                color: #0f172a;

                .meta-val {
                  font-weight: 600;
                  color: #0f172a;

                  &.date-val {
                    color: #0369a1;
                    font-family: monospace;
                  }
                }
              }
            }
          }

          // Triple Decision Cards
          .decision-radios-triple {
            display: grid;
            grid-template-columns: repeat(3, 1fr);
            gap: 0.75rem;
            margin-bottom: 1rem;

            .radio-option {
              display: flex;
              cursor: pointer;
              padding: 0.75rem;
              border: 2px solid #e2e8f0;
              border-radius: 10px;
              transition: all 0.2s;
              background: #ffffff;

              input[type="radio"] {
                display: none;
              }

              .radio-content {
                display: flex;
                flex-direction: column;
                gap: 0.35rem;

                .radio-icon {
                  font-size: 1.3rem;
                }

                .radio-title {
                  font-weight: 700;
                  font-size: 0.85rem;
                }

                .radio-desc {
                  font-size: 0.7rem;
                  line-height: 1.3;
                }
              }

              &.approve {
                .radio-icon { color: #16a34a; }
                .radio-title { color: #166534; }
                .radio-desc { color: #15803d; }

                &.selected {
                  border-color: #16a34a;
                  background: #f0fdf4;
                  box-shadow: 0 0 0 2px rgba(22, 163, 74, 0.2);
                }
              }

              &.sendback {
                .radio-icon { color: #d97706; }
                .radio-title { color: #92400e; }
                .radio-desc { color: #b45309; }

                &.selected {
                  border-color: #d97706;
                  background: #fffbeb;
                  box-shadow: 0 0 0 2px rgba(217, 119, 6, 0.2);
                }
              }

              &.reject {
                .radio-icon { color: #dc2626; }
                .radio-title { color: #991b1b; }
                .radio-desc { color: #b91c1c; }

                &.selected {
                  border-color: #dc2626;
                  background: #fef2f2;
                  box-shadow: 0 0 0 2px rgba(220, 38, 38, 0.2);
                }
              }
            }
          }

          .info-note, .warning-note, .danger-note {
            padding: 0.75rem 1rem;
            border-radius: 8px;
            font-size: 0.825rem;
            margin-bottom: 1rem;
            display: flex;
            gap: 0.6rem;
            align-items: flex-start;
            line-height: 1.4;

            i {
              font-size: 1rem;
              margin-top: 0.1rem;
            }
          }

          .info-note { background: #eff6ff; color: #1e40af; border: 1px solid #bfdbfe; }
          .warning-note { background: #fffbeb; color: #b45309; border: 1px solid #fde68a; }
          .danger-note { background: #fef2f2; color: #b91c1c; border: 1px solid #fecaca; }

          .form-label {
            display: block;
            font-size: 0.85rem;
            color: #334155;
            margin-bottom: 0.35rem;
          }

          .form-control {
            width: 100%;
            padding: 0.65rem 0.85rem;
            border-radius: 8px;
            border: 1px solid #cbd5e1;
            font-size: 0.85rem;
            box-sizing: border-box;
            outline: none;
            resize: vertical;

            &:focus {
              border-color: #2563eb;
              box-shadow: 0 0 0 3px rgba(37, 99, 235, 0.1);
            }
          }

          .workspace-footer {
            display: flex;
            justify-content: flex-end;
            gap: 0.75rem;
            padding-top: 0.5rem;
            border-top: 1px solid #e2e8f0;
          }
        }
      }
    }

    .text-break {
      word-break: break-all;
    }

    .alert-danger {
      background: #fef2f2;
      border: 1px solid #fecaca;
      color: #991b1b;
      padding: 0.75rem 1rem;
      border-radius: 8px;
      margin-bottom: 1rem;
    }
  `],
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class DepartmentCheckerComponent implements OnInit, OnDestroy {
  readonly assignedDocs = signal<DeptCheckerDoc[]>([]);
  readonly myBlocks = signal<CheckerAssignedBlock[]>([]);
  readonly departments = signal<MasterLookupOption[]>([]);
  readonly allCategories = signal<MasterLookupOption[]>([]);

  readonly loading = signal<boolean>(false);
  readonly loadingBlocks = signal<boolean>(false);
  readonly submitting = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);

  readonly selectedDepartmentId = signal<number | null>(null);
  readonly selectedCategoryId = signal<number | null>(null);
  readonly selectedWardId = signal<number | null>(null);
  readonly page = signal<number>(1);
  readonly pageSize = signal<number>(20);
  readonly totalCount = signal<number>(0);
  readonly totalPages = signal<number>(1);

  searchQuery = '';
  showReviewModal = signal<boolean>(false);
  selectedDoc = signal<DeptCheckerDoc | null>(null);
  selectedDocSummary = signal<DocumentSummary | null>(null);
  selectedAction = signal<'Approve' | 'Reject' | 'SendBack'>('Approve');
  reviewRemarks = '';

  readonly filteredCategories = computed(() => {
    const deptId = this.selectedDepartmentId();
    const cats = this.allCategories();
    if (!deptId) return cats;
    return cats.filter((c) => !c.departmentId || c.departmentId === deptId);
  });

  readonly totalAssignedPendingCount = computed(() =>
    this.myBlocks().reduce((sum, b) => sum + (b.pendingDocumentCount || 0), 0)
  );

  readonly hasActiveFilters = computed(() =>
    this.selectedDepartmentId() !== null ||
    this.selectedCategoryId() !== null ||
    this.selectedWardId() !== null ||
    this.searchQuery.trim().length > 0
  );

  // Live Inspection / Document Preview signals
  loadingPreview = signal(false);
  previewError = signal<string | null>(null);
  previewType = signal<'pdf' | 'image' | 'text' | 'unsupported'>('unsupported');
  safePdfUrl = signal<SafeResourceUrl | null>(null);
  safeImageUrl = signal<SafeUrl | null>(null);
  textContent = signal<string | null>(null);
  zoomLevel = signal<number>(100);
  rotationAngle = signal<number>(0);
  private objectUrlToRevoke: string | null = null;

  // Dynamic Metadata inspection signals
  loadingMetadata = signal(false);
  metadataFields = signal<DocumentMetadataField[]>([]);

  constructor(
    private readonly api: ApiService,
    private readonly documentsService: DocumentsService,
    private readonly sanitizer: DomSanitizer,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadMasterFilters();
    this.refreshAll();
  }

  ngOnDestroy(): void {
    this.cleanupPreview();
  }

  refreshAll(): void {
    this.loadMyBlocks();
    this.loadQueue();
  }

  loadMasterFilters(): void {
    this.documentsService.getDepartments().subscribe({
      next: (list) => this.departments.set(list || []),
      error: () => {},
    });
    this.documentsService.getMasterCategories().subscribe({
      next: (list) => this.allCategories.set(list || []),
      error: () => {},
    });
  }

  loadMyBlocks(): void {
    this.loadingBlocks.set(true);
    this.api.get<CheckerAssignedBlock[]>('/api/v1/documents/dept-checker/my-blocks').subscribe({
      next: (blocks) => {
        this.myBlocks.set(blocks || []);
        this.loadingBlocks.set(false);
      },
      error: () => {
        this.myBlocks.set([]);
        this.loadingBlocks.set(false);
      },
    });
  }

  loadQueue(): void {
    this.loading.set(true);
    this.errorMessage.set(null);

    const params: Record<string, string | number> = {
      page: this.page(),
      pageSize: this.pageSize(),
    };
    if (this.selectedDepartmentId()) params['departmentId'] = this.selectedDepartmentId()!;
    if (this.selectedCategoryId()) params['categoryId'] = this.selectedCategoryId()!;
    if (this.selectedWardId()) params['wardId'] = this.selectedWardId()!;
    if (this.searchQuery.trim()) params['search'] = this.searchQuery.trim();

    this.api.get<PagedDeptCheckerResponse>('/api/v1/documents/dept-checker/queue', params).subscribe({
      next: (res) => {
        this.assignedDocs.set(res.items || []);
        this.totalCount.set(res.totalCount || 0);
        this.totalPages.set(Math.max(1, res.totalPages || 1));
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load Department Checker queue:', err);
        this.errorMessage.set('Failed to load assigned queue. Please try again.');
        this.loading.set(false);
      },
    });
  }

  onDepartmentChange(departmentId: number | null): void {
    this.selectedDepartmentId.set(departmentId);
    const currentCat = this.selectedCategoryId();
    if (currentCat && departmentId) {
      const stillValid = this.allCategories().some(
        (c) => c.id === currentCat && (!c.departmentId || c.departmentId === departmentId)
      );
      if (!stillValid) {
        this.selectedCategoryId.set(null);
      }
    }
    this.page.set(1);
    this.loadQueue();
  }

  onCategoryChange(categoryId: number | null): void {
    this.selectedCategoryId.set(categoryId);
    this.page.set(1);
    this.loadQueue();
  }

  selectBlockChip(wardId: number | null): void {
    this.selectedWardId.set(wardId);
    this.page.set(1);
    this.loadQueue();
  }

  onSearch(): void {
    this.page.set(1);
    this.loadQueue();
  }

  resetFilters(): void {
    this.selectedDepartmentId.set(null);
    this.selectedCategoryId.set(null);
    this.selectedWardId.set(null);
    this.searchQuery = '';
    this.page.set(1);
    this.loadQueue();
  }

  goToPage(nextPage: number): void {
    if (nextPage < 1 || nextPage > this.totalPages()) return;
    this.page.set(nextPage);
    this.loadQueue();
  }

  previewDocument(doc: DeptCheckerDoc): void {
    this.dialog.open<unknown, DocumentViewerDialogData>(DocumentViewerDialogComponent, {
      data: {
        documentId: String(doc.documentId),
        documentTitle: doc.title || doc.filename,
        filename: doc.filename,
      },
      width: '95vw',
      maxWidth: '1300px',
      height: '92vh',
      panelClass: 'dms-dialog-panel',
    });
  }

  openReviewModal(doc: DeptCheckerDoc, action: 'Approve' | 'Reject' | 'SendBack'): void {
    this.selectedDoc.set(doc);
    this.selectedAction.set(action);
    this.reviewRemarks = '';
    this.showReviewModal.set(true);

    this.loadInspectionPreview(doc.documentId, doc.filename);
    this.loadInspectionMetadata(doc.documentId);
  }

  closeReviewModal(): void {
    this.showReviewModal.set(false);
    this.selectedDoc.set(null);
    this.selectedDocSummary.set(null);
    this.reviewRemarks = '';
    this.cleanupPreview();
    this.metadataFields.set([]);
  }

  private loadInspectionPreview(docId: number, filename?: string): void {
    this.cleanupPreview();
    this.loadingPreview.set(true);
    this.previewError.set(null);

    this.documentsService.getDocumentBlob(docId.toString()).subscribe({
      next: (blob) => {
        const mime = (blob.type || '').toLowerCase();
        const ext = (filename || '').split('.').pop()?.toLowerCase() || '';

        this.objectUrlToRevoke = window.URL.createObjectURL(blob);

        if (mime.includes('pdf') || ext === 'pdf') {
          this.previewType.set('pdf');
          this.safePdfUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.objectUrlToRevoke));
        } else if (mime.startsWith('image/') || ['png', 'jpg', 'jpeg', 'webp', 'bmp', 'tif', 'tiff'].includes(ext)) {
          this.previewType.set('image');
          this.safeImageUrl.set(this.sanitizer.bypassSecurityTrustUrl(this.objectUrlToRevoke));
        } else if (mime.startsWith('text/') || ext === 'txt') {
          this.previewType.set('text');
          blob.text().then((t) => this.textContent.set(t));
        } else {
          this.previewType.set('unsupported');
        }
        this.loadingPreview.set(false);
      },
      error: async (err) => {
        this.loadingPreview.set(false);
        let detail = 'Physical file not found on storage server for this document.';
        if (err?.error instanceof Blob) {
          try {
            const txt = await err.error.text();
            const parsed = JSON.parse(txt);
            detail = parsed.detail || parsed.title || detail;
          } catch {
            // use fallback
          }
        } else if (err?.error?.detail) {
          detail = err.error.detail;
        } else if (err?.message) {
          detail = err.message;
        }
        this.previewError.set(detail);
      },
    });
  }

  private loadInspectionMetadata(docId: number): void {
    this.loadingMetadata.set(true);
    this.metadataFields.set([]);

    this.documentsService.getDocument(docId.toString()).subscribe({
      next: (summary) => {
        this.selectedDocSummary.set(summary);
      },
      error: () => {},
    });

    this.documentsService.getMetadataDefinition(docId).subscribe({
      next: (fields) => {
        this.metadataFields.set(fields || []);
        this.loadingMetadata.set(false);
      },
      error: () => {
        this.loadingMetadata.set(false);
      },
    });
  }

  // Zoom and Rotation controls
  zoomIn(): void {
    this.zoomLevel.update((z) => Math.min(z + 25, 300));
  }

  zoomOut(): void {
    this.zoomLevel.update((z) => Math.max(z - 25, 50));
  }

  resetZoom(): void {
    this.zoomLevel.set(100);
    this.rotationAngle.set(0);
  }

  rotateRight(): void {
    this.rotationAngle.update((a) => (a + 90) % 360);
  }

  downloadCurrentDocument(): void {
    const doc = this.selectedDoc();
    if (doc) {
      this.documentsService.downloadDocument(doc.documentId.toString(), doc.filename);
    }
  }

  private cleanupPreview(): void {
    if (this.objectUrlToRevoke) {
      window.URL.revokeObjectURL(this.objectUrlToRevoke);
      this.objectUrlToRevoke = null;
    }
    this.safePdfUrl.set(null);
    this.safeImageUrl.set(null);
    this.textContent.set(null);
    this.zoomLevel.set(100);
    this.rotationAngle.set(0);
  }

  isSubmitDisabled(): boolean {
    const action = this.selectedAction();
    if (action === 'Reject' || action === 'SendBack') {
      return !this.reviewRemarks.trim();
    }
    return false;
  }

  submitButtonClass(): string {
    const action = this.selectedAction();
    if (action === 'Approve') return 'btn-approve';
    if (action === 'SendBack') return 'btn-sendback';
    return 'btn-reject';
  }

  remarksPlaceholder(): string {
    const action = this.selectedAction();
    if (action === 'Approve') return 'Add optional approval notes or instructions...';
    if (action === 'SendBack') return 'Explain what needs to be re-scanned or corrected by Agency Checker...';
    return 'Provide the mandatory reversion reason...';
  }

  submitReview(): void {
    const doc = this.selectedDoc();
    const action = this.selectedAction();
    if (!doc) return;

    if ((action === 'Reject' || action === 'SendBack') && !this.reviewRemarks.trim()) {
      alert('Remarks are required for this action.');
      return;
    }

    this.submitting.set(true);

    const payload = {
      action,
      remarks: this.reviewRemarks.trim() || undefined,
    };

    this.api.post(`/api/v1/documents/${doc.documentId}/dept-checker-review`, payload).subscribe({
      next: () => {
        this.submitting.set(false);
        this.closeReviewModal();
        this.refreshAll();
      },
      error: (err) => {
        console.error('Failed to submit review:', err);
        alert(err.error?.detail || 'Failed to submit review. Please try again.');
        this.submitting.set(false);
      },
    });
  }
}
