import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { guestGuard } from './core/guards/guest.guard';
import { passwordChangeGuard } from './core/guards/password-change.guard';
import { permissionGuard } from './core/guards/permission.guard';
import { registrationOpenGuard } from './core/guards/registration-open.guard';
import { PermissionNames } from './core/models/role.models';

export const routes: Routes = [
  {
    path: 'login',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/login/login.component').then((m) => m.LoginComponent),
  },
  {
    path: 'login/two-factor',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/two-factor-login/two-factor-login.component').then(
        (m) => m.TwoFactorLoginComponent,
      ),
  },
  {
    path: 'register',
    canActivate: [guestGuard, registrationOpenGuard],
    loadComponent: () =>
      import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
  },
  {
    path: 'forgot-password',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/forgot-password/forgot-password.component').then(
        (m) => m.ForgotPasswordComponent,
      ),
  },
  {
    path: 'reset-password',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/reset-password/reset-password.component').then(
        (m) => m.ResetPasswordComponent,
      ),
  },
  {
    path: 'confirm-email',
    loadComponent: () =>
      import('./features/auth/confirm-email/confirm-email.component').then(
        (m) => m.ConfirmEmailComponent,
      ),
  },
  {
    path: 'change-password',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/auth/change-password/change-password.component').then(
        (m) => m.ChangePasswordComponent,
      ),
  },
  {
    path: '',
    canActivate: [authGuard, passwordChangeGuard],
    canActivateChild: [passwordChangeGuard],
    loadComponent: () =>
      import('./layout/main-layout/main-layout.component').then((m) => m.MainLayoutComponent),
    children: [
      {
        path: 'dashboard',
        canActivate: [authGuard, permissionGuard(PermissionNames.DashboardRead)],
        loadComponent: () =>
          import('./features/dashboard/dashboard/dashboard.component').then(
            (m) => m.DashboardComponent,
          ),
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/profile/profile/profile.component').then((m) => m.ProfileComponent),
      },
      {
        path: 'users',
        canActivate: [authGuard, permissionGuard(PermissionNames.UsersRead)],
        loadComponent: () =>
          import('./features/users/users-list/users-list.component').then(
            (m) => m.UsersListComponent,
          ),
      },
      {
        path: 'roles',
        canActivate: [authGuard, permissionGuard(PermissionNames.RolesRead)],
        loadComponent: () =>
          import('./features/roles/roles/roles.component').then((m) => m.RolesComponent),
      },
      {
        path: 'sessions',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/sessions/sessions/sessions.component').then(
            (m) => m.SessionsComponent,
          ),
      },
      {
        path: 'api-keys',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/api-keys/api-keys/api-keys.component').then((m) => m.ApiKeysComponent),
      },
      {
        path: 'access-requests',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/access-requests/my-access/my-access.component').then(
            (m) => m.MyAccessComponent,
          ),
      },
      {
        path: 'access-requests/review',
        canActivate: [authGuard, permissionGuard(PermissionNames.AccessReview)],
        loadComponent: () =>
          import('./features/access-requests/review/review.component').then(
            (m) => m.AccessReviewComponent,
          ),
      },
      {
        path: 'oidc/clients',
        canActivate: [authGuard, permissionGuard(PermissionNames.OidcClientsRead)],
        loadComponent: () =>
          import('./features/oidc/clients/clients.component').then((m) => m.OidcClientsComponent),
      },
      {
        path: 'access-simulator',
        canActivate: [authGuard, permissionGuard(PermissionNames.AccessSimulate)],
        loadComponent: () =>
          import('./features/access-simulator/access-simulator/access-simulator.component').then(
            (m) => m.AccessSimulatorComponent,
          ),
      },
      {
        path: 'audit',
        canActivate: [authGuard, permissionGuard(PermissionNames.AuditRead)],
        loadComponent: () =>
          import('./features/audit/audit/audit.component').then((m) => m.AuditComponent),
      },
      {
        path: 'assistant',
        canActivate: [authGuard, permissionGuard(PermissionNames.AssistantUse)],
        loadComponent: () =>
          import('./features/assistant/assistant/assistant.component').then(
            (m) => m.AssistantComponent,
          ),
      },
      { path: '', pathMatch: 'full', redirectTo: 'profile' },
    ],
  },
  {
    path: 'oidc/authorize',
    canActivate: [passwordChangeGuard],
    loadComponent: () =>
      import('./features/oidc/authorize/authorize.component').then((m) => m.OidcAuthorizeComponent),
  },
  {
    path: 'oidc/signed-out',
    loadComponent: () =>
      import('./features/oidc/signed-out/signed-out.component').then(
        (m) => m.OidcSignedOutComponent,
      ),
  },
  { path: '**', redirectTo: 'login' },
];
