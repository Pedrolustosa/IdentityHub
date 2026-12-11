import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { guestGuard } from './core/guards/guest.guard';
import { roleGuard } from './core/guards/role.guard';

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
      import('./features/auth/two-factor-login/two-factor-login.component').then((m) => m.TwoFactorLoginComponent),
  },
  {
    path: 'register',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
  },
  {
    path: 'forgot-password',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/forgot-password/forgot-password.component').then((m) => m.ForgotPasswordComponent),
  },
  {
    path: 'reset-password',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/reset-password/reset-password.component').then((m) => m.ResetPasswordComponent),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./layout/main-layout/main-layout.component').then((m) => m.MainLayoutComponent),
    children: [
      {
        path: 'dashboard',
        canActivate: [authGuard, roleGuard],
        data: { roles: ['Admin'] },
        loadComponent: () =>
          import('./features/dashboard/dashboard/dashboard.component').then((m) => m.DashboardComponent),
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/profile/profile/profile.component').then((m) => m.ProfileComponent),
      },
      {
        path: 'users',
        canActivate: [roleGuard],
        data: { roles: ['Admin'] },
        loadComponent: () =>
          import('./features/users/users-list/users-list.component').then((m) => m.UsersListComponent),
      },
      {
        path: 'sessions',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/sessions/sessions/sessions.component').then((m) => m.SessionsComponent),
      },
      {
        path: 'api-keys',
        canActivate: [authGuard],
        loadComponent: () =>
          import('./features/api-keys/api-keys/api-keys.component').then((m) => m.ApiKeysComponent),
      },
      {
        path: 'audit',
        canActivate: [authGuard, roleGuard],
        data: { roles: ['Admin'] },
        loadComponent: () => import('./features/audit/audit/audit.component').then((m) => m.AuditComponent),
      },
      {
        path: 'assistant',
        canActivate: [authGuard, roleGuard],
        data: { roles: ['Admin'] },
        loadComponent: () =>
          import('./features/assistant/assistant/assistant.component').then((m) => m.AssistantComponent),
      },
      { path: '', pathMatch: 'full', redirectTo: 'profile' },
    ],
  },
  { path: '**', redirectTo: 'login' },
];
