import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Dialog } from '@angular/cdk/dialog';
import { ApiService } from '../../../core/services/api.service';
import { AuthService } from '../../../core/services/auth.service';
import { DocumentsService, MasterLookupOption } from '../../documents/documents.service';
import { DocumentViewerDialogComponent, DocumentViewerDialogData } from '../../documents/viewer/document-viewer-dialog.component';

export interface PendingDeptAdminDoc {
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
  assignedCheckerName?: string;
  scannedByUserId: number;
  scannedByUserName?: string;
  scannedAt: string;
  agingHours?: number;
  isSlaBreached?: boolean;
}

export interface DepartmentCheckerUser {
  id: number;
  fullName: string;
  email: string;
  roleName: string;
  departmentName?: string;
  zoneId?: number;
  zoneName?: string;
  assignedBlockCount: number;
  assignedBlockNames?: string;
}

export interface ZoneBlockAssignment {
  wardId: number;
  wardName: string;
  wardNumber: number;
  zoneId: number;
  zoneName: string;
  assignedCheckerId?: number | null;
  assignedCheckerName?: string | null;
  assignedCheckerEmail?: string | null;
  assignedAt?: string | null;
  pendingDocumentCount: number;
}

export interface PagedQueueResponse {
  items: PendingDeptAdminDoc[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

@Component({
  selector: 'app-department-admin',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="dept-admin-container">
      <!-- Header -->
      <header class="page-header">
        <div class="header-content">
          <div class="title-row">
            <h1><i class="fa-solid fa-layer-group"></i> Zonal Block Allocation & Document Routing</h1>
            @if (activeZoneLabel()) {
              <span class="zone-pill">
                <i class="fa-solid fa-map-location-dot"></i> {{ activeZoneLabel() }}
              </span>
            }
          </div>
          <p>
            Assign unique Blocks to Department Checkers in your Zone. Once a Block is assigned, all documents from any department/branch in that Block automatically appear in that Checker's queue.
          </p>
        </div>

        <div class="header-actions">
          @if (isSuperAdmin()) {
            <select
              class="form-select zone-select"
              [ngModel]="selectedZoneId()"
              (ngModelChange)="onZoneChange($event)"
              aria-label="Filter by Zone"
            >
              <option [ngValue]="null">All Zones (A–D)</option>
              @for (z of zones(); track z.id) {
                <option [ngValue]="z.id">{{ z.name }}</option>
              }
            </select>
          }
          <button class="btn btn-outline" (click)="refreshAll()">
            <i class="fa-solid fa-rotate"></i> Refresh
          </button>
        </div>
      </header>

      <!-- Feedback Banner -->
      @if (toastMessage()) {
        <div class="alert alert-success">
          <i class="fa-solid fa-circle-check"></i>
          <span>{{ toastMessage() }}</span>
          <button class="banner-close" (click)="toastMessage.set(null)">&times;</button>
        </div>
      }

      @if (errorMessage()) {
        <div class="alert alert-danger">
          <i class="fa-solid fa-triangle-exclamation"></i>
          <span>{{ errorMessage() }}</span>
          <button class="banner-close" (click)="errorMessage.set(null)">&times;</button>
        </div>
      }

      <!-- KPI Strip -->
      <div class="kpi-strip">
        <div class="kpi-card">
          <div class="kpi-icon blue"><i class="fa-solid fa-cubes"></i></div>
          <div>
            <div class="kpi-val">{{ zoneBlocks().length }}</div>
            <div class="kpi-label">Total Blocks in Scope</div>
          </div>
        </div>
        <div class="kpi-card">
          <div class="kpi-icon green"><i class="fa-solid fa-check-double"></i></div>
          <div>
            <div class="kpi-val">{{ assignedBlocksCount() }}</div>
            <div class="kpi-label">Assigned Blocks</div>
          </div>
        </div>
        <div class="kpi-card">
          <div class="kpi-icon amber"><i class="fa-solid fa-circle-exclamation"></i></div>
          <div>
            <div class="kpi-val">{{ unassignedBlocksCount() }}</div>
            <div class="kpi-label">Unassigned Blocks</div>
          </div>
        </div>
        <div class="kpi-card">
          <div class="kpi-icon purple"><i class="fa-solid fa-users-gear"></i></div>
          <div>
            <div class="kpi-val">{{ deptCheckers().length }}</div>
            <div class="kpi-label">Active Zone Checkers</div>
          </div>
        </div>
        <div class="kpi-card" [class.highlight-warn]="unmappedCount() > 0" (click)="switchToBackfillTab()" style="cursor:pointer;">
          <div class="kpi-icon red"><i class="fa-solid fa-map-pin"></i></div>
          <div>
            <div class="kpi-val">{{ unmappedCount() }}</div>
            <div class="kpi-label">Docs Missing Block</div>
          </div>
        </div>
      </div>

      <!-- Navigation Tabs -->
      <div class="tabs-bar">
        <button
          class="tab-btn"
          [class.active]="activeTab() === 'blocks'"
          (click)="setActiveTab('blocks')"
        >
          <i class="fa-solid fa-diagram-project"></i>
          Block Allocation ({{ zoneBlocks().length }})
        </button>
        <button
          class="tab-btn"
          [class.active]="activeTab() === 'backfill'"
          (click)="setActiveTab('backfill')"
        >
          <i class="fa-solid fa-map-pin"></i>
          Unmapped Block Docs
          @if (unmappedCount() > 0) {
            <span class="tab-badge warn">{{ unmappedCount() }}</span>
          }
        </button>
        <button
          class="tab-btn"
          [class.active]="activeTab() === 'allDocs'"
          (click)="setActiveTab('allDocs')"
        >
          <i class="fa-solid fa-folder-tree"></i>
          All Pending Zone Docs
        </button>
      </div>

      <!-- TAB 1: ZONE BLOCK ALLOCATION -->
      @if (activeTab() === 'blocks') {
        <!-- Checkers Overview Cards -->
        <section class="section-block">
          <div class="section-header">
            <div>
              <h2><i class="fa-solid fa-user-shield"></i> Department Checkers (1 Block → 1 Checker)</h2>
              <p class="section-sub">Click "Manage Blocks" on any Checker to assign or update their Blocks.</p>
            </div>
          </div>

          @if (deptCheckers().length === 0 && !loadingBlocks()) {
            <div class="empty-inline">
              <i class="fa-solid fa-user-slash"></i>
              No active Department Checkers found in this Zone. Ask Super Admin to create/assign a Department Checker to this Zone.
            </div>
          } @else {
            <div class="checkers-grid">
              @for (checker of deptCheckers(); track checker.id) {
                <div class="checker-card">
                  <div class="checker-top">
                    <div class="checker-avatar">{{ (checker.fullName || 'C').charAt(0).toUpperCase() }}</div>
                    <div class="checker-info">
                      <div class="checker-name">{{ checker.fullName }}</div>
                      <div class="checker-meta">{{ checker.email }}</div>
                      @if (checker.zoneName) {
                        <span class="mini-zone">{{ checker.zoneName }}</span>
                      }
                    </div>
                  </div>
                  <div class="checker-blocks">
                    <div class="blocks-count-label">
                      Assigned Blocks: <strong>{{ checker.assignedBlockCount }}</strong>
                    </div>
                    <div class="blocks-list-text">
                      @if (checker.assignedBlockNames) {
                        {{ checker.assignedBlockNames }}
                      } @else {
                        <span class="muted">No blocks assigned yet</span>
                      }
                    </div>
                  </div>
                  <button class="btn btn-sm btn-primary w-full" (click)="openManageCheckerModal(checker)">
                    <i class="fa-solid fa-sliders"></i> Manage Blocks
                  </button>
                </div>
              }
            </div>
          }
        </section>

        <!-- Blocks Matrix Table & Quick Bulk Assign -->
        <section class="section-block">
          <div class="filters-bar">
            <div class="search-box">
              <i class="fa-solid fa-magnifying-glass search-icon"></i>
              <input
                type="text"
                maxlength="100"
                placeholder="Filter blocks by block name or assigned checker..."
                [ngModel]="blockFilterText()"
                (ngModelChange)="blockFilterText.set($event)"
              />
            </div>

            <select
              class="form-select compact-select"
              [ngModel]="blockStatusFilter()"
              (ngModelChange)="blockStatusFilter.set($event)"
            >
              <option value="all">All Blocks</option>
              <option value="assigned">Assigned Only</option>
              <option value="unassigned">Unassigned Only</option>
            </select>
          </div>

          @if (selectedBlockIds().size > 0) {
            <div class="bulk-bar">
              <span><strong>{{ selectedBlockIds().size }}</strong> block(s) selected:</span>
              <select class="form-select compact-select" [(ngModel)]="bulkCheckerId">
                <option value="">-- Select Checker --</option>
                @for (checker of deptCheckers(); track checker.id) {
                  <option [value]="checker.id">{{ checker.fullName }} ({{ checker.assignedBlockCount }} blocks)</option>
                }
              </select>
              <button
                class="btn btn-sm btn-primary"
                [disabled]="!bulkCheckerId || submitting()"
                (click)="assignBulkSelectedBlocks()"
              >
                <i class="fa-solid fa-check"></i> Assign Selected Blocks
              </button>
              <button class="btn btn-sm btn-outline" (click)="clearBlockSelection()">Clear</button>
            </div>
          }

          @if (loadingBlocks()) {
            <div class="loading-state">
              <i class="fa-solid fa-circle-notch fa-spin"></i>
              <p>Loading Zone blocks and assignments...</p>
            </div>
          } @else if (filteredZoneBlocks().length === 0) {
            <div class="empty-state">
              <i class="fa-solid fa-cubes empty-icon"></i>
              <h3>No Matching Blocks</h3>
              <p>Try clearing the filter or verify blocks are configured for this Zone.</p>
            </div>
          } @else {
            <div class="table-card">
              <table class="data-table">
                <thead>
                  <tr>
                    <th style="width:42px;">
                      <input
                        type="checkbox"
                        [checked]="areAllFilteredBlocksSelected()"
                        (change)="toggleSelectAllFilteredBlocks($event)"
                      />
                    </th>
                    <th>Block</th>
                    <th>Zone</th>
                    <th>Assigned Checker (Unique)</th>
                    <th>Pending Docs</th>
                    <th class="text-right">Actions</th>
                  </tr>
                </thead>
                <tbody>
                  @for (blk of filteredZoneBlocks(); track blk.wardId) {
                    <tr>
                      <td>
                        <input
                          type="checkbox"
                          [checked]="selectedBlockIds().has(blk.wardId)"
                          (change)="toggleBlockSelection(blk.wardId)"
                        />
                      </td>
                      <td>
                        <div class="block-name-cell">
                          <span class="block-badge">{{ blk.wardName }}</span>
                          <small class="muted">#{{ blk.wardNumber }}</small>
                        </div>
                      </td>
                      <td>{{ blk.zoneName }}</td>
                      <td>
                        @if (blk.assignedCheckerId && blk.assignedCheckerName) {
                          <div class="assigned-user-cell">
                            <span class="status-chip assigned">
                              <i class="fa-solid fa-user-check"></i> {{ blk.assignedCheckerName }}
                            </span>
                            @if (blk.assignedCheckerEmail) {
                              <small class="muted">{{ blk.assignedCheckerEmail }}</small>
                            }
                          </div>
                        } @else {
                          <span class="status-chip unassigned">
                            <i class="fa-solid fa-circle-dot"></i> Unassigned
                          </span>
                        }
                      </td>
                      <td>
                        <span class="pending-count-pill" [class.has-docs]="blk.pendingDocumentCount > 0">
                          {{ blk.pendingDocumentCount }} pending
                        </span>
                      </td>
                      <td class="text-right">
                        <div class="action-buttons justify-end">
                          <button class="btn btn-sm btn-primary" (click)="openQuickBlockAssign(blk)">
                            <i class="fa-solid fa-user-pen"></i> {{ blk.assignedCheckerId ? 'Change' : 'Assign' }}
                          </button>
                          @if (blk.assignedCheckerId) {
                            <button
                              class="btn btn-sm btn-outline-danger"
                              [disabled]="submitting()"
                              (click)="unassignSingleBlock(blk)"
                              title="Unassign Checker from Block"
                            >
                              <i class="fa-solid fa-link-slash"></i>
                            </button>
                          }
                        </div>
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        </section>
      }

      <!-- TAB 2 & TAB 3: UNMAPPED BLOCK BACKFILL & ALL PENDING ZONE DOCS -->
      @if (activeTab() === 'backfill' || activeTab() === 'allDocs') {
        <div class="filters-bar">
          <div class="search-box">
            <i class="fa-solid fa-magnifying-glass search-icon"></i>
            <input
              type="text"
              maxlength="100"
              placeholder="Search documents by title, file #, file name, or batch #..."
              [(ngModel)]="searchQuery"
              (keyup.enter)="onQueueSearch()"
            />
          </div>
          <button class="btn btn-primary" (click)="onQueueSearch()">
            <i class="fa-solid fa-filter"></i> Search
          </button>
        </div>

        @if (loadingQueue()) {
          <div class="loading-state">
            <i class="fa-solid fa-circle-notch fa-spin"></i>
            <p>Loading documents...</p>
          </div>
        } @else if (pendingDocs().length === 0) {
          <div class="empty-state">
            <i class="fa-solid fa-circle-check empty-icon success-icon"></i>
            <h3>
              {{ activeTab() === 'backfill' ? 'No Documents Missing Block' : 'No Pending Zone Documents' }}
            </h3>
            <p>
              {{
                activeTab() === 'backfill'
                  ? 'All pending documents already have a Zone and Block mapped and are automatically routed to their Block Checkers.'
                  : 'There are currently no documents awaiting Department Verification in this scope.'
              }}
            </p>
          </div>
        } @else {
          <div class="table-card">
            <table class="data-table">
              <thead>
                <tr>
                  <th>Doc ID</th>
                  <th>Document Title</th>
                  <th>Branch / Dept & Category</th>
                  <th>Zone / Block</th>
                  <th>Auto-Routed Checker</th>
                  <th>Scanned</th>
                  <th>Status</th>
                  <th class="text-right">Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (doc of pendingDocs(); track doc.documentId) {
                  <tr>
                    <td>
                      <span class="badge badge-id">#{{ doc.documentId }}</span>
                      @if (doc.fileNumber) {
                        <div class="file-num-sub">{{ doc.fileNumber }}</div>
                      }
                    </td>
                    <td>
                      <div class="doc-title-cell">
                        <span class="doc-title" (click)="previewDocument(doc)">{{ doc.title || doc.filename }}</span>
                        <small class="doc-filename">{{ doc.filename }}</small>
                      </div>
                    </td>
                    <td>
                      <div class="dept-cat-cell">
                        <span class="dept-badge">{{ doc.departmentName || 'General' }}</span>
                        @if (doc.categoryName) {
                          <small class="muted">{{ doc.categoryName }}</small>
                        }
                      </div>
                    </td>
                    <td>
                      @if (doc.blockName) {
                        <div class="zone-block-cell">
                          <span class="block-badge">{{ doc.blockName }}</span>
                          <small class="muted">{{ doc.zoneName || 'Zone' }}</small>
                        </div>
                      } @else {
                        <span class="status-chip missing-block">
                          <i class="fa-solid fa-triangle-exclamation"></i> Block Missing
                        </span>
                      }
                    </td>
                    <td>
                      @if (doc.assignedCheckerName) {
                        <span class="status-chip assigned">{{ doc.assignedCheckerName }}</span>
                      } @else {
                        <span class="muted">No checker assigned to block</span>
                      }
                    </td>
                    <td>
                      <div>{{ doc.scannedByUserName || 'Operator' }}</div>
                      <small class="muted">{{ doc.scannedAt | date:'mediumDate' }}</small>
                    </td>
                    <td>
                      <span class="status-chip pending-check">{{ doc.digitizationStatus }}</span>
                    </td>
                    <td class="text-right">
                      <div class="action-buttons justify-end">
                        <button class="btn btn-sm btn-outline" (click)="previewDocument(doc)" title="Preview File">
                          <i class="fa-solid fa-eye"></i> View
                        </button>
                        <button class="btn btn-sm btn-primary" (click)="openBackfillModal(doc)">
                          <i class="fa-solid fa-map-pin"></i> {{ doc.blockName ? 'Update Block' : 'Assign Block' }}
                        </button>
                      </div>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }

      <!-- MODAL 1: Manage Checker Blocks (Multi-select Unique Blocks for Checker) -->
      @if (showManageCheckerModal() && activeChecker()) {
        <div class="modal-backdrop">
          <div class="modal-card modal-lg">
            <div class="modal-header">
              <h2>
                <i class="fa-solid fa-sliders"></i> Manage Blocks — {{ activeChecker()?.fullName }}
              </h2>
              <button class="close-btn" (click)="closeManageCheckerModal()">&times;</button>
            </div>
            <div class="modal-body">
              <p class="modal-helper">
                Select one or more Blocks for <strong>{{ activeChecker()?.fullName }}</strong>.
                Because each Block belongs to one unique Checker, selecting a Block currently assigned to someone else will transfer it here automatically.
              </p>

              <div class="modal-toolbar">
                <span><strong>{{ modalCheckedWardIds().size }}</strong> block(s) selected</span>
                <div class="toolbar-btns">
                  <button class="btn btn-xs btn-outline" (click)="selectOnlyUnassignedInModal()">Select Unassigned</button>
                  <button class="btn btn-xs btn-outline" (click)="clearModalBlocks()">Clear All</button>
                </div>
              </div>

              <div class="blocks-checkbox-grid">
                @for (blk of zoneBlocks(); track blk.wardId) {
                  <label
                    class="block-check-item"
                    [class.checked]="modalCheckedWardIds().has(blk.wardId)"
                    [class.other-owner]="blk.assignedCheckerId && blk.assignedCheckerId !== activeChecker()?.id"
                  >
                    <input
                      type="checkbox"
                      [checked]="modalCheckedWardIds().has(blk.wardId)"
                      (change)="toggleModalWard(blk.wardId)"
                    />
                    <div class="block-check-content">
                      <div class="block-check-title">
                        <span>{{ blk.wardName }}</span>
                        <small class="pending-tag">{{ blk.pendingDocumentCount }} pending</small>
                      </div>
                      <div class="block-check-sub">
                        @if (!blk.assignedCheckerId) {
                          <span class="free-text">Unassigned</span>
                        } @else if (blk.assignedCheckerId === activeChecker()?.id) {
                          <span class="own-text">Currently assigned to this checker</span>
                        } @else {
                          <span class="transfer-text">Currently: {{ blk.assignedCheckerName }} (will transfer)</span>
                        }
                      </div>
                    </div>
                  </label>
                }
              </div>
            </div>
            <div class="modal-footer">
              <button class="btn btn-outline" (click)="closeManageCheckerModal()" [disabled]="submitting()">Cancel</button>
              <button class="btn btn-primary" (click)="saveCheckerBlocks()" [disabled]="submitting()">
                @if (submitting()) {
                  <i class="fa-solid fa-circle-notch fa-spin"></i> Saving...
                } @else {
                  <i class="fa-solid fa-check"></i> Save Block Assignment
                }
              </button>
            </div>
          </div>
        </div>
      }

      <!-- MODAL 2: Quick Assign Single Block to Checker -->
      @if (showQuickBlockModal() && activeBlock()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <div class="modal-header">
              <h2><i class="fa-solid fa-user-check"></i> Assign Checker to {{ activeBlock()?.wardName }}</h2>
              <button class="close-btn" (click)="closeQuickBlockModal()">&times;</button>
            </div>
            <div class="modal-body">
              <div class="doc-summary-box">
                <p><strong>Block:</strong> {{ activeBlock()?.wardName }} (#{{ activeBlock()?.wardNumber }})</p>
                <p><strong>Zone:</strong> {{ activeBlock()?.zoneName }}</p>
                <p><strong>Pending Documents:</strong> {{ activeBlock()?.pendingDocumentCount }}</p>
              </div>
              <div class="form-group">
                <label class="form-label">Department Checker <span class="required">*</span></label>
                <select class="form-select" [(ngModel)]="quickCheckerId">
                  <option value="">-- Select Department Checker --</option>
                  @for (checker of deptCheckers(); track checker.id) {
                    <option [value]="checker.id">
                      {{ checker.fullName }} ({{ checker.assignedBlockCount }} blocks)
                    </option>
                  }
                </select>
              </div>
            </div>
            <div class="modal-footer">
              <button class="btn btn-outline" (click)="closeQuickBlockModal()" [disabled]="submitting()">Cancel</button>
              <button class="btn btn-primary" (click)="confirmQuickBlockAssign()" [disabled]="!quickCheckerId || submitting()">
                @if (submitting()) {
                  <i class="fa-solid fa-circle-notch fa-spin"></i> Saving...
                } @else {
                  <i class="fa-solid fa-check"></i> Assign Checker
                }
              </button>
            </div>
          </div>
        </div>
      }

      <!-- MODAL 3: Backfill Zone & Block on Document -->
      @if (showBackfillModal() && selectedDoc()) {
        <div class="modal-backdrop">
          <div class="modal-card">
            <div class="modal-header">
              <h2><i class="fa-solid fa-map-pin"></i> Assign Zone & Block to Document</h2>
              <button class="close-btn" (click)="closeBackfillModal()">&times;</button>
            </div>
            <div class="modal-body">
              <div class="doc-summary-box">
                <p><strong>Document ID:</strong> #{{ selectedDoc()?.documentId }}</p>
                <p><strong>Title:</strong> {{ selectedDoc()?.title || selectedDoc()?.filename }}</p>
                <p><strong>Department:</strong> {{ selectedDoc()?.departmentName || 'N/A' }}</p>
              </div>

              <div class="form-group">
                <label class="form-label">Zone <span class="required">*</span></label>
                <select
                  class="form-select"
                  [(ngModel)]="backfillZoneId"
                  (ngModelChange)="onBackfillZoneChange($event)"
                  [disabled]="!isSuperAdmin() && !!userZoneId()"
                >
                  <option value="">-- Select Zone --</option>
                  @for (z of zones(); track z.id) {
                    <option [value]="z.id">{{ z.name }}</option>
                  }
                </select>
              </div>

              <div class="form-group">
                <label class="form-label">Block <span class="required">*</span></label>
                <select class="form-select" [(ngModel)]="backfillWardId">
                  <option value="">-- Select Block --</option>
                  @for (w of backfillWards(); track w.id) {
                    <option [value]="w.id">{{ w.name }}</option>
                  }
                </select>
              </div>
            </div>
            <div class="modal-footer">
              <button class="btn btn-outline" (click)="closeBackfillModal()" [disabled]="submitting()">Cancel</button>
              <button
                class="btn btn-primary"
                (click)="confirmBackfillBlock()"
                [disabled]="!backfillZoneId || !backfillWardId || submitting()"
              >
                @if (submitting()) {
                  <i class="fa-solid fa-circle-notch fa-spin"></i> Saving...
                } @else {
                  <i class="fa-solid fa-check"></i> Save Block & Route
                }
              </button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    .dept-admin-container { padding: 1.5rem; max-width: 1440px; margin: 0 auto; }

    .page-header {
      display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; margin-bottom: 1.25rem; flex-wrap: wrap;
      .title-row { display: flex; align-items: center; gap: 0.75rem; flex-wrap: wrap; }
      h1 { font-size: 1.5rem; font-weight: 700; color: #0f172a; margin: 0; display: flex; align-items: center; gap: 0.5rem; i { color: #2563eb; } }
      p { color: #64748b; margin: 0.35rem 0 0; font-size: 0.9rem; max-width: 780px; }
    }

    .zone-pill {
      display: inline-flex; align-items: center; gap: 0.4rem; padding: 0.25rem 0.75rem; border-radius: 9999px;
      background: #eff6ff; color: #1d4ed8; border: 1px solid #bfdbfe; font-size: 0.8rem; font-weight: 600;
    }

    .header-actions { display: flex; align-items: center; gap: 0.75rem; }
    .zone-select { width: auto; min-width: 170px; }

    .kpi-strip {
      display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 0.85rem; margin-bottom: 1.25rem;
    }
    .kpi-card {
      background: #fff; border: 1px solid #e2e8f0; border-radius: 0.75rem; padding: 0.9rem 1rem;
      display: flex; align-items: center; gap: 0.85rem; box-shadow: 0 1px 2px rgba(0,0,0,0.03);
      &.highlight-warn { border-color: #fca5a5; background: #fef2f2; }
    }
    .kpi-icon {
      width: 40px; height: 40px; border-radius: 0.6rem; display: flex; align-items: center; justify-content: center; font-size: 1.05rem;
      &.blue { background: #eff6ff; color: #2563eb; }
      &.green { background: #dcfce7; color: #16a34a; }
      &.amber { background: #fef3c7; color: #d97706; }
      &.purple { background: #f3e8ff; color: #7c3aed; }
      &.red { background: #fee2e2; color: #dc2626; }
    }
    .kpi-val { font-size: 1.35rem; font-weight: 700; color: #0f172a; line-height: 1.1; }
    .kpi-label { font-size: 0.78rem; color: #64748b; margin-top: 0.15rem; }

    .tabs-bar {
      display: flex; gap: 0.5rem; border-bottom: 2px solid #e2e8f0; margin-bottom: 1.25rem; flex-wrap: wrap;
    }
    .tab-btn {
      background: transparent; border: none; padding: 0.7rem 1.1rem; font-size: 0.9rem; font-weight: 600;
      color: #64748b; cursor: pointer; border-bottom: 2px solid transparent; margin-bottom: -2px;
      display: inline-flex; align-items: center; gap: 0.5rem;
      &:hover { color: #1e293b; }
      &.active { color: #2563eb; border-bottom-color: #2563eb; }
    }
    .tab-badge.warn {
      background: #dc2626; color: #fff; font-size: 0.72rem; padding: 0.1rem 0.45rem; border-radius: 9999px;
    }

    .section-block { margin-bottom: 1.5rem; }
    .section-header {
      margin-bottom: 0.85rem;
      h2 { font-size: 1.1rem; font-weight: 700; color: #1e293b; margin: 0; display: flex; align-items: center; gap: 0.45rem; }
      .section-sub { margin: 0.2rem 0 0; font-size: 0.84rem; color: #64748b; }
    }

    .checkers-grid {
      display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 0.9rem;
    }
    .checker-card {
      background: #fff; border: 1px solid #e2e8f0; border-radius: 0.75rem; padding: 1rem;
      display: flex; flex-direction: column; justify-content: space-between; gap: 0.75rem;
      box-shadow: 0 1px 3px rgba(0,0,0,0.04);
    }
    .checker-top { display: flex; align-items: center; gap: 0.75rem; }
    .checker-avatar {
      width: 38px; height: 38px; border-radius: 50%; background: #2563eb; color: #fff;
      font-weight: 700; display: flex; align-items: center; justify-content: center; flex-shrink: 0;
    }
    .checker-name { font-weight: 700; color: #0f172a; font-size: 0.95rem; }
    .checker-meta { font-size: 0.76rem; color: #64748b; word-break: break-all; }
    .mini-zone {
      display: inline-block; margin-top: 0.2rem; font-size: 0.7rem; padding: 0.1rem 0.45rem;
      border-radius: 4px; background: #f1f5f9; color: #475569; font-weight: 600;
    }
    .checker-blocks { background: #f8fafc; border-radius: 0.5rem; padding: 0.6rem 0.75rem; border: 1px solid #e2e8f0; }
    .blocks-count-label { font-size: 0.78rem; color: #475569; margin-bottom: 0.2rem; }
    .blocks-list-text { font-size: 0.82rem; color: #0f172a; font-weight: 500; line-height: 1.35; }
    .w-full { width: 100%; justify-content: center; }

    .filters-bar {
      display: flex; gap: 0.75rem; margin-bottom: 1rem; flex-wrap: wrap;
      .search-box {
        position: relative; flex: 1; min-width: 240px;
        .search-icon { position: absolute; left: 0.85rem; top: 50%; transform: translateY(-50%); color: #94a3b8; }
        input {
          width: 100%; padding: 0.6rem 0.85rem 0.6rem 2.4rem; border: 1px solid #cbd5e1; border-radius: 0.5rem;
          font-size: 0.88rem; outline: none; box-sizing: border-box;
          &:focus { border-color: #2563eb; box-shadow: 0 0 0 3px rgba(37, 99, 235, 0.1); }
        }
      }
    }
    .compact-select { width: auto; min-width: 180px; }

    .bulk-bar {
      display: flex; align-items: center; gap: 0.75rem; background: #eff6ff; border: 1px solid #bfdbfe;
      border-radius: 0.6rem; padding: 0.65rem 1rem; margin-bottom: 1rem; flex-wrap: wrap; font-size: 0.86rem; color: #1e3a8a;
    }

    .table-card {
      background: #fff; border-radius: 0.75rem; border: 1px solid #e2e8f0; overflow-x: auto; box-shadow: 0 1px 3px rgba(0,0,0,0.05);
    }
    .data-table {
      width: 100%; border-collapse: collapse; text-align: left; font-size: 0.88rem;
      th { background: #f8fafc; padding: 0.8rem 0.95rem; font-weight: 600; color: #475569; border-bottom: 1px solid #e2e8f0; white-space: nowrap; }
      td { padding: 0.8rem 0.95rem; border-bottom: 1px solid #f1f5f9; vertical-align: middle; }
      tbody tr:hover { background: #f8fafc; }
    }
    .text-right { text-align: right; }
    .justify-end { justify-content: flex-end; }
    .muted { color: #64748b; font-size: 0.78rem; }

    .block-name-cell { display: flex; align-items: center; gap: 0.5rem; }
    .block-badge {
      display: inline-block; padding: 0.2rem 0.6rem; border-radius: 6px;
      background: #eef2ff; color: #3730a3; font-weight: 600; font-size: 0.8rem; border: 1px solid #c7d2fe;
    }
    .assigned-user-cell, .dept-cat-cell, .zone-block-cell { display: flex; flex-direction: column; gap: 0.15rem; }

    .pending-count-pill {
      display: inline-block; padding: 0.2rem 0.55rem; border-radius: 9999px; font-size: 0.76rem; font-weight: 600;
      background: #f1f5f9; color: #64748b;
      &.has-docs { background: #fef3c7; color: #92400e; }
    }

    .doc-title-cell {
      display: flex; flex-direction: column;
      .doc-title { font-weight: 600; color: #0f172a; cursor: pointer; &:hover { color: #2563eb; text-decoration: underline; } }
      .doc-filename { color: #64748b; font-size: 0.76rem; }
    }
    .file-num-sub { font-size: 0.72rem; color: #475569; margin-top: 0.15rem; }

    .badge-id { background: #f1f5f9; color: #475569; padding: 0.2rem 0.5rem; border-radius: 0.35rem; font-weight: 600; font-size: 0.76rem; }
    .dept-badge {
      display: inline-block; width: fit-content; padding: 0.18rem 0.5rem; border-radius: 6px;
      background: #f0fdf4; color: #166534; border: 1px solid #bbf7d0; font-size: 0.78rem; font-weight: 600;
    }

    .status-chip {
      display: inline-flex; align-items: center; gap: 0.35rem; padding: 0.22rem 0.6rem; border-radius: 9999px;
      font-size: 0.76rem; font-weight: 600; width: fit-content;
      &.assigned { background: #dcfce7; color: #166534; }
      &.unassigned { background: #f1f5f9; color: #64748b; }
      &.pending-check { background: #fffbeb; color: #b45309; border: 1px solid #fde68a; }
      &.missing-block { background: #fee2e2; color: #991b1b; border: 1px solid #fecaca; }
    }

    .action-buttons { display: flex; gap: 0.45rem; }

    .btn {
      display: inline-flex; align-items: center; gap: 0.4rem; padding: 0.5rem 0.95rem; border-radius: 0.5rem;
      font-size: 0.86rem; font-weight: 600; cursor: pointer; border: 1px solid transparent; transition: all 0.15s;
      &:disabled { opacity: 0.55; cursor: not-allowed; }
      &.btn-primary { background: #2563eb; color: #fff; &:hover:not(:disabled) { background: #1d4ed8; } }
      &.btn-outline { background: #fff; border: 1px solid #cbd5e1; color: #334155; &:hover:not(:disabled) { background: #f8fafc; } }
      &.btn-outline-danger { background: #fff; border: 1px solid #fecaca; color: #dc2626; &:hover:not(:disabled) { background: #fef2f2; } }
      &.btn-sm { padding: 0.35rem 0.7rem; font-size: 0.8rem; }
      &.btn-xs { padding: 0.25rem 0.55rem; font-size: 0.75rem; }
    }

    .loading-state, .empty-state {
      text-align: center; padding: 3.5rem 2rem; background: #fff; border-radius: 0.75rem; border: 1px solid #e2e8f0; color: #64748b;
      i { font-size: 2.3rem; margin-bottom: 0.85rem; color: #2563eb; &.success-icon { color: #16a34a; } }
      h3 { font-size: 1.15rem; color: #1e293b; margin-bottom: 0.4rem; }
    }
    .empty-inline {
      padding: 1rem; border-radius: 0.6rem; background: #fffbeb; border: 1px solid #fde68a; color: #92400e; font-size: 0.88rem;
      display: flex; align-items: center; gap: 0.5rem;
    }

    .modal-backdrop {
      position: fixed; top: 0; left: 0; width: 100vw; height: 100vh; background: rgba(15, 23, 42, 0.6);
      display: flex; align-items: center; justify-content: center; z-index: 1050; padding: 1rem;
    }
    .modal-card {
      background: #fff; border-radius: 0.75rem; width: 100%; max-width: 500px; box-shadow: 0 20px 25px -5px rgba(0, 0, 0, 0.15);
      overflow: hidden; max-height: 90vh; display: flex; flex-direction: column;
      &.modal-lg { max-width: 780px; }
    }
    .modal-header {
      padding: 1rem 1.25rem; background: #f8fafc; border-bottom: 1px solid #e2e8f0;
      display: flex; justify-content: space-between; align-items: center;
      h2 { font-size: 1.08rem; font-weight: 700; color: #0f172a; margin: 0; display: flex; align-items: center; gap: 0.5rem; i { color: #2563eb; } }
      .close-btn { background: none; border: none; font-size: 1.5rem; line-height: 1; color: #64748b; cursor: pointer; &:hover { color: #0f172a; } }
    }
    .modal-body { padding: 1.25rem; overflow-y: auto; }
    .modal-helper { font-size: 0.86rem; color: #475569; margin: 0 0 0.85rem; line-height: 1.45; }
    .modal-toolbar {
      display: flex; justify-content: space-between; align-items: center; margin-bottom: 0.75rem; font-size: 0.84rem;
      .toolbar-btns { display: flex; gap: 0.45rem; }
    }
    .blocks-checkbox-grid {
      display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 0.65rem; max-height: 360px; overflow-y: auto;
    }
    .block-check-item {
      display: flex; align-items: flex-start; gap: 0.55rem; padding: 0.65rem 0.75rem; border: 1px solid #cbd5e1;
      border-radius: 0.5rem; cursor: pointer; transition: all 0.12s; background: #fff;
      &.checked { border-color: #2563eb; background: #eff6ff; }
      &.other-owner:not(.checked) { background: #fafafa; }
      input { margin-top: 0.2rem; }
    }
    .block-check-content { flex: 1; }
    .block-check-title { display: flex; justify-content: space-between; align-items: center; font-weight: 600; font-size: 0.86rem; color: #0f172a; }
    .pending-tag { font-size: 0.72rem; font-weight: 500; color: #64748b; }
    .block-check-sub { font-size: 0.74rem; margin-top: 0.15rem; }
    .free-text { color: #16a34a; }
    .own-text { color: #1d4ed8; }
    .transfer-text { color: #d97706; }

    .doc-summary-box {
      background: #f1f5f9; padding: 0.85rem; border-radius: 0.5rem; margin-bottom: 1rem; font-size: 0.85rem;
      p { margin: 0.2rem 0; }
    }
    .form-group {
      margin-bottom: 1rem;
      .form-label { display: block; font-weight: 600; font-size: 0.85rem; color: #334155; margin-bottom: 0.35rem; .required { color: #ef4444; } }
    }
    .form-select {
      width: 100%; padding: 0.58rem 0.75rem; border: 1px solid #cbd5e1; border-radius: 0.5rem;
      font-size: 0.875rem; outline: none; background: #fff;
      &:focus { border-color: #2563eb; }
    }
    .modal-footer {
      padding: 0.9rem 1.25rem; background: #f8fafc; border-top: 1px solid #e2e8f0;
      display: flex; justify-content: flex-end; gap: 0.75rem;
    }

    .alert {
      display: flex; align-items: center; gap: 0.65rem; padding: 0.8rem 1rem; border-radius: 0.5rem; margin-bottom: 1rem; font-size: 0.88rem;
      .banner-close { margin-left: auto; background: none; border: none; font-size: 1.2rem; cursor: pointer; color: inherit; }
      &.alert-danger { background: #fef2f2; border: 1px solid #fecaca; color: #991b1b; }
      &.alert-success { background: #f0fdf4; border: 1px solid #bbf7d0; color: #166534; }
    }
  `],
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class DepartmentAdminComponent implements OnInit {
  readonly activeTab = signal<'blocks' | 'backfill' | 'allDocs'>('blocks');
  readonly zones = signal<MasterLookupOption[]>([]);
  readonly selectedZoneId = signal<number | null>(null);

  readonly zoneBlocks = signal<ZoneBlockAssignment[]>([]);
  readonly deptCheckers = signal<DepartmentCheckerUser[]>([]);
  readonly pendingDocs = signal<PendingDeptAdminDoc[]>([]);
  readonly unmappedCount = signal<number>(0);

  readonly loadingBlocks = signal<boolean>(false);
  readonly loadingQueue = signal<boolean>(false);
  readonly submitting = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);
  readonly toastMessage = signal<string | null>(null);

  // Block table filters & multi-select
  readonly blockFilterText = signal<string>('');
  readonly blockStatusFilter = signal<'all' | 'assigned' | 'unassigned'>('all');
  readonly selectedBlockIds = signal<Set<number>>(new Set());
  bulkCheckerId = '';

  // Queue search
  searchQuery = '';

  // Modals
  readonly showManageCheckerModal = signal<boolean>(false);
  readonly activeChecker = signal<DepartmentCheckerUser | null>(null);
  readonly modalCheckedWardIds = signal<Set<number>>(new Set());

  readonly showQuickBlockModal = signal<boolean>(false);
  readonly activeBlock = signal<ZoneBlockAssignment | null>(null);
  quickCheckerId = '';

  readonly showBackfillModal = signal<boolean>(false);
  readonly selectedDoc = signal<PendingDeptAdminDoc | null>(null);
  readonly backfillWards = signal<MasterLookupOption[]>([]);
  backfillZoneId: number | '' = '';
  backfillWardId: number | '' = '';

  readonly isSuperAdmin = computed(() => {
    const u = this.authService.currentUser();
    return u?.roleLevel === 1 || u?.roleId === 1;
  });

  readonly userZoneId = computed<number | null>(() => {
    const raw = this.authService.currentUser()?.zoneId;
    const parsed = raw ? Number(raw) : NaN;
    return Number.isFinite(parsed) && parsed > 0 ? parsed : null;
  });

  readonly activeZoneLabel = computed(() => {
    const u = this.authService.currentUser();
    if (!this.isSuperAdmin()) {
      if (u?.zoneName) return u.zoneName;
      const zid = this.userZoneId();
      if (zid) {
        return this.zones().find((z) => z.id === zid)?.name || `Zone #${zid}`;
      }
      return '';
    }
    const sel = this.selectedZoneId();
    if (sel) {
      return this.zones().find((z) => z.id === sel)?.name || `Zone #${sel}`;
    }
    return 'All Zones';
  });

  readonly assignedBlocksCount = computed(() =>
    this.zoneBlocks().filter((b) => !!b.assignedCheckerId).length
  );

  readonly unassignedBlocksCount = computed(() =>
    this.zoneBlocks().filter((b) => !b.assignedCheckerId).length
  );

  readonly filteredZoneBlocks = computed(() => {
    const txt = this.blockFilterText().trim().toLowerCase();
    const status = this.blockStatusFilter();
    return this.zoneBlocks().filter((b) => {
      if (status === 'assigned' && !b.assignedCheckerId) return false;
      if (status === 'unassigned' && b.assignedCheckerId) return false;
      if (!txt) return true;
      return (
        b.wardName.toLowerCase().includes(txt) ||
        b.zoneName.toLowerCase().includes(txt) ||
        (b.assignedCheckerName || '').toLowerCase().includes(txt)
      );
    });
  });

  constructor(
    private readonly api: ApiService,
    private readonly authService: AuthService,
    private readonly documentsService: DocumentsService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadZones();
    this.refreshAll();
  }

  refreshAll(): void {
    this.loadZoneBlocks();
    this.loadDeptCheckers();
    this.loadUnmappedBadgeCount();
    if (this.activeTab() !== 'blocks') {
      this.loadQueue();
    }
  }

  loadZones(): void {
    this.documentsService.getZones().subscribe({
      next: (list) => this.zones.set(list || []),
      error: () => {},
    });
  }

  onZoneChange(zoneId: number | null): void {
    this.selectedZoneId.set(zoneId);
    this.clearBlockSelection();
    this.refreshAll();
  }

  setActiveTab(tab: 'blocks' | 'backfill' | 'allDocs'): void {
    this.activeTab.set(tab);
    if (tab !== 'blocks') {
      this.loadQueue();
    }
  }

  switchToBackfillTab(): void {
    this.setActiveTab('backfill');
  }

  private getZoneParam(): Record<string, number> {
    if (this.isSuperAdmin() && this.selectedZoneId()) {
      return { zoneId: this.selectedZoneId()! };
    }
    return {};
  }

  loadZoneBlocks(): void {
    this.loadingBlocks.set(true);
    this.errorMessage.set(null);
    this.api.get<ZoneBlockAssignment[]>('/api/v1/documents/dept-admin/zone-blocks', this.getZoneParam()).subscribe({
      next: (blocks) => {
        this.zoneBlocks.set(blocks || []);
        this.loadingBlocks.set(false);
      },
      error: (err) => {
        console.error('Failed to load zone blocks:', err);
        this.errorMessage.set(err.error?.detail || 'Failed to load zone blocks.');
        this.loadingBlocks.set(false);
      },
    });
  }

  loadDeptCheckers(): void {
    this.api.get<DepartmentCheckerUser[]>('/api/v1/documents/dept-admin/checkers', this.getZoneParam()).subscribe({
      next: (checkers) => this.deptCheckers.set(checkers || []),
      error: (err) => console.error('Failed to load department checkers:', err),
    });
  }

  loadUnmappedBadgeCount(): void {
    const params: any = { page: 1, pageSize: 1, onlyUnmappedBlock: true, ...this.getZoneParam() };
    this.api.get<PagedQueueResponse>('/api/v1/documents/dept-admin/queue', params).subscribe({
      next: (res) => this.unmappedCount.set(res?.totalCount || 0),
      error: () => {},
    });
  }

  loadQueue(): void {
    this.loadingQueue.set(true);
    this.errorMessage.set(null);
    const params: any = {
      page: 1,
      pageSize: 50,
      onlyUnmappedBlock: this.activeTab() === 'backfill',
      ...this.getZoneParam(),
    };
    if (this.searchQuery.trim()) {
      params.search = this.searchQuery.trim();
    }

    this.api.get<PagedQueueResponse>('/api/v1/documents/dept-admin/queue', params).subscribe({
      next: (res) => {
        this.pendingDocs.set(res.items || []);
        if (this.activeTab() === 'backfill') {
          this.unmappedCount.set(res.totalCount || 0);
        }
        this.loadingQueue.set(false);
      },
      error: (err) => {
        console.error('Failed to load pending queue:', err);
        this.errorMessage.set('Failed to load queue. Please try again.');
        this.loadingQueue.set(false);
      },
    });
  }

  onQueueSearch(): void {
    this.loadQueue();
  }

  // Multi-select Block checkboxes
  toggleBlockSelection(wardId: number): void {
    this.selectedBlockIds.update((set) => {
      const next = new Set(set);
      if (next.has(wardId)) next.delete(wardId);
      else next.add(wardId);
      return next;
    });
  }

  areAllFilteredBlocksSelected(): boolean {
    const filtered = this.filteredZoneBlocks();
    if (filtered.length === 0) return false;
    const selected = this.selectedBlockIds();
    return filtered.every((b) => selected.has(b.wardId));
  }

  toggleSelectAllFilteredBlocks(event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    const filtered = this.filteredZoneBlocks();
    this.selectedBlockIds.update((set) => {
      const next = new Set(set);
      for (const b of filtered) {
        if (checked) next.add(b.wardId);
        else next.delete(b.wardId);
      }
      return next;
    });
  }

  clearBlockSelection(): void {
    this.selectedBlockIds.set(new Set());
    this.bulkCheckerId = '';
  }

  assignBulkSelectedBlocks(): void {
    const wardIds = Array.from(this.selectedBlockIds());
    if (!this.bulkCheckerId || wardIds.length === 0) return;

    this.submitting.set(true);
    this.api
      .post('/api/v1/documents/dept-admin/assign-blocks', {
        checkerUserId: Number(this.bulkCheckerId),
        wardIds,
        zoneId: this.selectedZoneId(),
        replaceCheckerBlocks: false,
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.clearBlockSelection();
          this.toastMessage.set('Selected block(s) assigned cleanly. Documents in those blocks now route automatically.');
          this.refreshAll();
        },
        error: (err) => {
          this.submitting.set(false);
          this.errorMessage.set(err.error?.detail || 'Failed to assign selected blocks.');
        },
      });
  }

  // Modal 1: Manage Checker Blocks (Full replacement checklist for a Checker)
  openManageCheckerModal(checker: DepartmentCheckerUser): void {
    this.activeChecker.set(checker);
    const currentOwned = this.zoneBlocks()
      .filter((b) => b.assignedCheckerId === checker.id)
      .map((b) => b.wardId);
    this.modalCheckedWardIds.set(new Set(currentOwned));
    this.showManageCheckerModal.set(true);
  }

  closeManageCheckerModal(): void {
    this.showManageCheckerModal.set(false);
    this.activeChecker.set(null);
  }

  toggleModalWard(wardId: number): void {
    this.modalCheckedWardIds.update((set) => {
      const next = new Set(set);
      if (next.has(wardId)) next.delete(wardId);
      else next.add(wardId);
      return next;
    });
  }

  selectOnlyUnassignedInModal(): void {
    const checkerId = this.activeChecker()?.id;
    const ids = this.zoneBlocks()
      .filter((b) => !b.assignedCheckerId || b.assignedCheckerId === checkerId)
      .map((b) => b.wardId);
    this.modalCheckedWardIds.set(new Set(ids));
  }

  clearModalBlocks(): void {
    this.modalCheckedWardIds.set(new Set());
  }

  saveCheckerBlocks(): void {
    const checker = this.activeChecker();
    if (!checker) return;

    this.submitting.set(true);
    this.api
      .post('/api/v1/documents/dept-admin/assign-blocks', {
        checkerUserId: checker.id,
        wardIds: Array.from(this.modalCheckedWardIds()),
        zoneId: this.selectedZoneId(),
        replaceCheckerBlocks: true,
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeManageCheckerModal();
          this.toastMessage.set(`Updated Block assignments for ${checker.fullName}.`);
          this.refreshAll();
        },
        error: (err) => {
          this.submitting.set(false);
          this.errorMessage.set(err.error?.detail || 'Failed to save block assignments.');
        },
      });
  }

  // Modal 2: Quick Assign Single Block
  openQuickBlockAssign(blk: ZoneBlockAssignment): void {
    this.activeBlock.set(blk);
    this.quickCheckerId = blk.assignedCheckerId ? String(blk.assignedCheckerId) : '';
    this.showQuickBlockModal.set(true);
  }

  closeQuickBlockModal(): void {
    this.showQuickBlockModal.set(false);
    this.activeBlock.set(null);
  }

  confirmQuickBlockAssign(): void {
    const blk = this.activeBlock();
    if (!blk || !this.quickCheckerId) return;

    this.submitting.set(true);
    this.api
      .post('/api/v1/documents/dept-admin/assign-blocks', {
        checkerUserId: Number(this.quickCheckerId),
        wardIds: [blk.wardId],
        zoneId: blk.zoneId,
        replaceCheckerBlocks: false,
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeQuickBlockModal();
          this.toastMessage.set(`${blk.wardName} assigned cleanly.`);
          this.refreshAll();
        },
        error: (err) => {
          this.submitting.set(false);
          this.errorMessage.set(err.error?.detail || 'Failed to assign block.');
        },
      });
  }

  unassignSingleBlock(blk: ZoneBlockAssignment): void {
    this.submitting.set(true);
    this.api
      .delete(`/api/v1/documents/dept-admin/blocks/${blk.wardId}/assignment`, this.getZoneParam())
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.toastMessage.set(`${blk.wardName} unassigned.`);
          this.refreshAll();
        },
        error: (err) => {
          this.submitting.set(false);
          this.errorMessage.set(err.error?.detail || 'Failed to unassign block.');
        },
      });
  }

  // Modal 3: Backfill Zone & Block
  previewDocument(doc: PendingDeptAdminDoc): void {
    this.dialog.open<DocumentViewerDialogComponent, DocumentViewerDialogData>(DocumentViewerDialogComponent, {
      data: {
        documentId: String(doc.documentId),
        documentTitle: doc.title || doc.filename,
        filename: doc.filename,
      },
      width: '90vw',
      maxWidth: '1100px',
    });
  }

  openBackfillModal(doc: PendingDeptAdminDoc): void {
    this.selectedDoc.set(doc);
    const defaultZone = this.isSuperAdmin()
      ? (doc.zoneId || this.selectedZoneId() || '')
      : (this.userZoneId() || doc.zoneId || '');
    this.backfillZoneId = defaultZone;
    this.backfillWardId = doc.wardId || '';
    if (defaultZone) {
      this.loadBackfillWards(Number(defaultZone));
    } else {
      this.backfillWards.set([]);
    }
    this.showBackfillModal.set(true);
  }

  closeBackfillModal(): void {
    this.showBackfillModal.set(false);
    this.selectedDoc.set(null);
  }

  onBackfillZoneChange(zoneId: number | ''): void {
    this.backfillZoneId = zoneId;
    this.backfillWardId = '';
    if (zoneId) {
      this.loadBackfillWards(Number(zoneId));
    } else {
      this.backfillWards.set([]);
    }
  }

  private loadBackfillWards(zoneId: number): void {
    this.documentsService.getWards(zoneId).subscribe({
      next: (list) => this.backfillWards.set(list || []),
      error: () => this.backfillWards.set([]),
    });
  }

  confirmBackfillBlock(): void {
    const doc = this.selectedDoc();
    if (!doc || !this.backfillZoneId || !this.backfillWardId) return;

    this.submitting.set(true);
    this.api
      .post(`/api/v1/documents/${doc.documentId}/backfill-block`, {
        zoneId: Number(this.backfillZoneId),
        wardId: Number(this.backfillWardId),
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeBackfillModal();
          this.toastMessage.set(`Document #${doc.documentId} block updated and auto-routed to the Block Checker.`);
          this.loadUnmappedBadgeCount();
          this.loadZoneBlocks();
          this.loadQueue();
        },
        error: (err) => {
          this.submitting.set(false);
          this.errorMessage.set(err.error?.detail || 'Failed to update Zone & Block.');
        },
      });
  }
}
