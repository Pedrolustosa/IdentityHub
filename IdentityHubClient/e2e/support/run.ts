import { existsSync, readFileSync } from 'node:fs';
import { RUN_FILE } from './env.mjs';

export interface RunInfo {
  readonly apiUrl: string;
  readonly clientUrl: string;
  readonly admin: { readonly email: string; readonly password: string };
}

let cached: RunInfo | undefined;

export function runInfo(): RunInfo {
  if (cached) {
    return cached;
  }
  if (!existsSync(RUN_FILE)) {
    throw new Error(
      'e2e/.tmp/run.json not found. Start the suite with "npm run e2e" so e2e/support/start-api.mjs creates it.',
    );
  }
  const parsed = JSON.parse(readFileSync(RUN_FILE, 'utf8')) as Partial<RunInfo>;
  if (!parsed.apiUrl || !parsed.admin?.email || !parsed.admin.password) {
    throw new Error(
      'e2e/.tmp/run.json is incomplete. Delete e2e/.tmp and run "npm run e2e" again.',
    );
  }
  cached = parsed as RunInfo;
  return cached;
}
