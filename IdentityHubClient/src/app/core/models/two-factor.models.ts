export interface TwoFactorStatus {
  enabled: boolean;
  recoveryCodesLeft: number;
}

export interface TwoFactorSetup {
  sharedKey: string;
  otpAuthUri: string;
}

export interface RecoveryCodes {
  recoveryCodes: string[];
}
