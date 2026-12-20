import type { AppLanguage } from '../services/language.service';

export const Roles = {
  Admin: 'Admin',
  User: 'User',
} as const;

export type SystemRoleName = (typeof Roles)[keyof typeof Roles];

export type RoleName = string;

export function isSystemRole(role: string): role is SystemRoleName {
  return role === Roles.Admin || role === Roles.User;
}

export interface User {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  roles: string[];
  twoFactorEnabled: boolean;
  hasAvatar: boolean;
  avatarVersion: number | null;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  user: User;
  mustChangePassword: boolean;
}

export interface LoginResponse {
  requiresTwoFactor: boolean;
  challengeToken: string | null;
  auth: AuthResponse | null;
  mustChangePassword: boolean;
}

export type TwoFactorLoginCode = { code: string } | { recoveryCode: string };

export type TwoFactorLoginRequest = TwoFactorLoginCode & { challengeToken: string };

export interface LoginRequest {
  email: string;
  password: string;
}

export interface RegisterRequest {
  fullName: string;
  email: string;
  phoneNumber: string | null;
  password: string;
  role: RoleName;
  language: AppLanguage;
}

export interface RegistrationOptions {
  roles: RoleName[];
  requireEmailConfirmation: boolean;
}

export interface ConfirmEmailRequest {
  userId: string;
  token: string;
}

export interface ResendConfirmationRequest {
  email: string;
  language: AppLanguage;
}

export interface UpdateProfileRequest {
  fullName: string;
  phoneNumber: string | null;
}

export interface ForgotPasswordRequest {
  email: string;
  language: AppLanguage;
}

export interface ResetPasswordRequest {
  email: string;
  token: string;
  newPassword: string;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  confirmNewPassword: string;
}

export interface MessageResponse {
  message: string;
}
