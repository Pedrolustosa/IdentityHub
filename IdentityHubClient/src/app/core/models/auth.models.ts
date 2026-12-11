import type { AppLanguage } from '../services/language.service';

export const Roles = {
  Admin: 'Admin',
  User: 'User',
} as const;

export type RoleName = (typeof Roles)[keyof typeof Roles];

export interface User {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string | null;
  roles: string[];
  twoFactorEnabled: boolean;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  user: User;
}

export interface LoginResponse {
  requiresTwoFactor: boolean;
  challengeToken: string | null;
  auth: AuthResponse | null;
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
}

export interface UpdateProfileRequest {
  fullName: string;
  phoneNumber: string | null;
  currentPassword: string | null;
  newPassword: string | null;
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

export interface MessageResponse {
  message: string;
}
