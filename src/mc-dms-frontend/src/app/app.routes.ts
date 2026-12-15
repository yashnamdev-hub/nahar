import { Routes } from '@angular/router';
import { AuthGuard } from './core/guards/auth.guard';
import { LayoutComponent } from './core/components/layout/layout.component';

export const routes: Routes = [
  // ─── Public Routes (no guard) ────────────────────────────────────────────
  {
    path: 'auth',
    children: [
      {
        path: 'login',
        loadComponent: () =>
          import('./features/auth/login/login.component').then(
            (m) => m.LoginComponent
          ),
      },
      {
        path: 'verify-2fa',
        loadComponent: () =>
          import('./features/auth/two-factor/two-factor.component').then(
            (m) => m.TwoFactorComponent
          ),
      },
      {
        path: 'forgot-password',
        loadComponent: () =>
          import('./features/auth/forgot-password/forgot-password.component').then(
            (m) => m.ForgotPasswordComponent
          ),
      },
      {
        path: '',
        redirectTo: 'login',
        pathMatch: 'full',
      },
    ],
  },

  // ─── Public Controlled Shared Document Route (No Auth Guard) ────────────
  {
    path: 'shared/:token',
    loadComponent: () =>
      import(
        './features/documents/shared-view/shared-viewer.component'
      ).then((m) => m.SharedViewerComponent),
  },

  // ─── Protected Routes (AuthGuard + LayoutComponent + DB MenuKey) ────────
  {
    path: '',
    component: LayoutComponent,
    canActivate: [AuthGuard],
    children: [
      {
        path: 'dashboard',
        canActivate: [AuthGuard],
        data: { menuKey: 'dashboard' },
        loadComponent: () =>
          import('./features/dashboard/dashboard.component').then(
            (m) => m.DashboardComponent
          ),
      },

      {
        path: 'documents',
        children: [
          {
            path: 'guidelines',
            canActivate: [AuthGuard],
            data: { menuKey: 'guidelines' },
            loadComponent: () =>
              import('./features/documents/guidelines/scan-guidelines.component').then(
                (m) => m.ScanGuidelinesComponent
              ),
          },
          {
            path: 'upload',
            canActivate: [AuthGuard],
            data: { menuKey: 'upload', requiresCreationRight: true },
            loadComponent: () =>
              import('./features/documents/upload/upload-document.component').then(
                (m) => m.UploadDocumentComponent
              ),
          },
          {
            path: 'metadata-entry',
            canActivate: [AuthGuard],
            data: { menuKey: 'metadata-entry', requiresCreationRight: true },
            loadComponent: () =>
              import('./features/documents/metadata-entry/metadata-entry.component').then(
                (m) => m.MetadataEntryComponent
              ),
          },
          {
            path: 'trash',
            canActivate: [AuthGuard],
            data: { menuKey: 'trash' },
            loadComponent: () =>
              import('./features/documents/trash/trash.component').then(
                (m) => m.TrashComponent
              ),
          },
          {
            path: '',
            canActivate: [AuthGuard],
            data: { menuKey: 'documents' },
            loadComponent: () =>
              import('./features/documents/register/document-register.component').then(
                (m) => m.DocumentRegisterComponent
              ),
          },
        ],
      },

      // Backward compatibility alias for /trash
      {
        path: 'trash',
        redirectTo: 'documents/trash',
        pathMatch: 'full',
      },

      {
        path: 'search',
        canActivate: [AuthGuard],
        data: { menuKey: 'search' },
        loadComponent: () =>
          import('./features/search/full-text-search.component').then(
            (m) => m.FullTextSearchComponent
          ),
      },

      {
        path: 'deeds',
        canActivate: [AuthGuard],
        data: { menuKey: 'deeds' },
        loadComponent: () =>
          import('./features/deeds/deed-register/deed-register.component').then(
            (m) => m.DeedRegisterComponent
          ),
      },

      {
        path: 'supervisor/indexing',
        canActivate: [AuthGuard],
        data: { menuKey: 'supervisor-indexing' },
        loadComponent: () =>
          import(
            './features/supervisor/document-indexing/document-indexing.component'
          ).then((m) => m.DocumentIndexingComponent),
      },

      {
        path: 'workflow/agency-checker',
        canActivate: [AuthGuard],
        data: { menuKey: 'agency-checker' },
        loadComponent: () =>
          import('./features/workflow/agency-checker/agency-checker.component').then(
            (m) => m.AgencyCheckerComponent
          ),
      },
      {
        path: 'workflow/department-admin',
        canActivate: [AuthGuard],
        data: { menuKey: 'dept-admin' },
        loadComponent: () =>
          import('./features/workflow/department-admin/department-admin.component').then(
            (m) => m.DepartmentAdminComponent
          ),
      },
      {
        path: 'workflow/department-checker',
        canActivate: [AuthGuard],
        data: { menuKey: 'dept-checker' },
        loadComponent: () =>
          import('./features/workflow/department-checker/department-checker.component').then(
            (m) => m.DepartmentCheckerComponent
          ),
      },
      {
        path: 'workflow/dept-checker',
        redirectTo: 'workflow/department-checker',
        pathMatch: 'full',
      },
      {
        path: 'workflow',
        canActivate: [AuthGuard],
        data: { menuKey: 'workflow' },
        loadComponent: () =>
          import('./features/workflow/workflow.component').then(
            (m) => m.WorkflowComponent
          ),
      },

      {
        path: 'ai-processing',
        canActivate: [AuthGuard],
        data: { menuKey: 'ai-processing' },
        loadComponent: () =>
          import('./features/ai/ai-processing.component').then(
            (m) => m.AiProcessingComponent
          ),
      },

      {
        path: 'batch',
        canActivate: [AuthGuard],
        data: { menuKey: 'batch' },
        loadComponent: () =>
          import('./features/batch/batch-processing.component').then(
            (m) => m.BatchProcessingComponent
          ),
      },

      {
        path: 'merge',
        canActivate: [AuthGuard],
        data: { menuKey: 'merge' },
        loadComponent: () =>
          import('./features/merge/merge-files.component').then(
            (m) => m.MergeFilesComponent
          ),
      },

      {
        path: 'admin',
        children: [
          {
            path: 'categories',
            canActivate: [AuthGuard],
            data: { menuKey: 'categories' },
            loadComponent: () =>
              import('./features/admin/categories/categories.component').then(
                (m) => m.CategoriesComponent
              ),
          },
          {
            path: 'users',
            canActivate: [AuthGuard],
            data: { menuKey: 'users' },
            loadComponent: () =>
              import('./features/admin/users/user-management.component').then(
                (m) => m.UserManagementComponent
              ),
          },
          {
            path: 'role-permissions',
            canActivate: [AuthGuard],
            data: { menuKey: 'role-permissions' },
            loadComponent: () =>
              import('./features/admin/role-permissions/role-permissions.component').then(
                (m) => m.RolePermissionsComponent
              ),
          },
          {
            path: 'ip-whitelist',
            canActivate: [AuthGuard],
            data: { menuKey: 'ip-whitelist' },
            loadComponent: () =>
              import('./features/admin/ip-whitelist/ip-whitelist.component').then(
                (m) => m.IpWhitelistComponent
              ),
          },
        ],
      },

      {
        path: 'reports',
        canActivate: [AuthGuard],
        data: { menuKey: 'reports' },
        loadComponent: () =>
          import('./features/reports/reports.component').then(
            (m) => m.ReportsComponent
          ),
      },

      {
        path: 'attendance',
        canActivate: [AuthGuard],
        data: { menuKey: 'attendance' },
        loadComponent: () =>
          import('./features/attendance/attendance.component').then(
            (m) => m.AttendanceComponent
          ),
      },

      {
        path: 'settings',
        canActivate: [AuthGuard],
        data: { menuKey: 'settings' },
        loadComponent: () =>
          import('./features/settings/settings.component').then(
            (m) => m.SettingsComponent
          ),
      },

      {
        path: 'multilingual-demo',
        canActivate: [AuthGuard],
        data: { menuKey: 'multilingual-demo' },
        loadComponent: () =>
          import('./features/multilingual-demo/multilingual-demo.component').then(
            (m) => m.MultilingualDemoComponent
          ),
      },

      {
        path: 'whatsapp',
        canActivate: [AuthGuard],
        data: { menuKey: 'whatsapp' },
        loadComponent: () =>
          import('./features/whatsapp/whatsapp-hub.component').then(
            (m) => m.WhatsAppHubComponent
          ),
      },

      {
        path: '',
        redirectTo: 'dashboard',
        pathMatch: 'full',
      },
    ],
  },

  {
    path: '**',
    redirectTo: 'auth/login',
  },
];
