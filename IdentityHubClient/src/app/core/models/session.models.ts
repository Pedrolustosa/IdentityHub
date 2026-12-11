export const UNKNOWN_DEVICE = 'Dispositivo desconhecido';

export interface Session {
  sessionId: string;
  deviceName: string;
  ipAddress: string | null;
  createdAt: string;
  lastUsedAt: string;
  isCurrent: boolean;
}
