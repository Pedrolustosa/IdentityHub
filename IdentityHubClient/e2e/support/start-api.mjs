import { spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { existsSync, mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { isAbsolute, join, relative } from 'node:path';
import { failureExitCode, formatDiagnostic } from './api-diagnostic.mjs';
import {
  API_DATA_DIR,
  API_DLL,
  API_HOST,
  API_ORIGIN,
  API_PORT,
  API_PROJECT_DIR,
  API_RELEASE_DIR,
  CLIENT_ORIGIN,
  CLOSED_API_DATA_DIR,
  CLOSED_API_ORIGIN,
  CLOSED_API_PORT,
  CLOSED_RUN_FILE,
  RUN_FILE,
  TMP_DIR,
} from './env.mjs';

const CLOSED = process.argv.includes('--registration-closed');
const INSTANCE = CLOSED
  ? {
      origin: CLOSED_API_ORIGIN,
      port: CLOSED_API_PORT,
      dataDir: CLOSED_API_DATA_DIR,
      runFile: CLOSED_RUN_FILE,
      label: 'E2E API (registration closed)',
    }
  : {
      origin: API_ORIGIN,
      port: API_PORT,
      dataDir: API_DATA_DIR,
      runFile: RUN_FILE,
      label: 'E2E API',
    };

const RATE_LIMIT_POLICIES = [
  'GlobalAnonymous',
  'Register',
  'Login',
  'RefreshToken',
  'ChangePassword',
  'PasswordReset',
  'TwoFactor',
  'ConnectToken',
  'ConfirmEmail',
  'ResendConfirmation',
];
const GENEROUS_PERMIT_LIMIT = '1000';
const HEALTH_DEADLINE_MS = 170_000;
const HEALTH_POLL_MS = 500;
const PLACEHOLDERS = ['changeme', 'change-me', 'secret', 'example', 'your-', 'default', 'password'];
const REPEATED = /(.)\1{4,}|(.{2,})\2{2,}/s;

function insideTmp(path) {
  const rel = relative(TMP_DIR, path);
  return rel !== '' && !rel.startsWith('..') && !isAbsolute(rel);
}

function newKey() {
  for (;;) {
    const key = randomBytes(48).toString('base64url');
    const lower = key.toLowerCase();
    if (
      new Set(key).size >= 12 &&
      !REPEATED.test(key) &&
      !PLACEHOLDERS.some((fragment) => lower.includes(fragment))
    ) {
      return key;
    }
  }
}

function newPassword() {
  return `Aa1!${randomBytes(16).toString('hex')}`;
}

function prepareDataDirectory() {
  if (!insideTmp(INSTANCE.dataDir)) {
    throw new Error('The E2E data directory must be inside e2e/.tmp.');
  }
  rmSync(INSTANCE.dataDir, { recursive: true, force: true });
  mkdirSync(join(INSTANCE.dataDir, 'keys'), { recursive: true });
}

function apiCommand() {
  if (existsSync(join(API_RELEASE_DIR, API_DLL))) {
    return { command: 'dotnet', args: [API_DLL], cwd: API_RELEASE_DIR };
  }
  return {
    command: 'dotnet',
    args: ['run', '--no-launch-profile', '-c', 'Release', '--project', API_PROJECT_DIR],
    cwd: API_PROJECT_DIR,
  };
}

function apiEnvironment(admin, jwtKey, auditKey) {
  const env = {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    ASPNETCORE_URLS: INSTANCE.origin,
    DOTNET_NOLOGO: 'true',
    DOTNET_CLI_TELEMETRY_OPTOUT: 'true',
    ConnectionStrings__Default: `Data Source=${join(INSTANCE.dataDir, 'identityhub.db')}`,
    Jwt__Key: jwtKey,
    Jwt__AccessTokenMinutes: '60',
    Audit__IntegrityKey: auditKey,
    SeedAdmin__FullName: 'E2E Admin',
    SeedAdmin__Email: admin.email,
    SeedAdmin__Password: admin.password,
    SeedAdmin__RequirePasswordChange: 'false',
    AllowedHosts: `${API_HOST};localhost`,
    Cors__Origins__0: CLIENT_ORIGIN,
    Auth__RefreshCookie__Secure: 'SameAsRequest',
    Auth__RefreshCookie__SameSite: 'Strict',
    Auth__RefreshCookie__AllowCrossSite: 'false',
    App__ClientBaseUrl: CLIENT_ORIGIN,
    Oidc__LoginUiUrl: CLIENT_ORIGIN,
    Oidc__SigningKeyPath: join(INSTANCE.dataDir, 'keys', 'oidc-signing.pem'),
    Oidc__EncryptionKeyPath: join(INSTANCE.dataDir, 'keys', 'oidc-encryption.pem'),
    DataProtection__KeysPath: join(INSTANCE.dataDir, 'keys', 'dataprotection'),
    Storage__AvatarsPath: join(INSTANCE.dataDir, 'avatars'),
    Backup__Enabled: 'false',
    Email__Provider: 'Log',
    Ai__Provider: 'Disabled',
    Telemetry__Enabled: 'false',
    Registration__RequireEmailConfirmation: 'false',
    Registration__PublicEnabled: CLOSED ? 'false' : 'true',
    Logging__LogLevel__Default: 'Warning',
    'Logging__LogLevel__Microsoft.EntityFrameworkCore.Database.Command': 'Warning',
  };
  for (const policy of RATE_LIMIT_POLICIES) {
    env[`RateLimiting__${policy}__PermitLimit`] = GENEROUS_PERMIT_LIMIT;
  }
  return env;
}

async function isReady() {
  try {
    const response = await fetch(`${INSTANCE.origin}/health/ready`);
    return response.ok;
  } catch {
    return false;
  }
}

function main() {
  prepareDataDirectory();

  const admin = {
    email: `e2e-admin-${randomBytes(4).toString('hex')}@example.test`,
    password: newPassword(),
  };
  writeFileSync(
    INSTANCE.runFile,
    JSON.stringify({
      apiUrl: INSTANCE.origin,
      clientUrl: CLIENT_ORIGIN,
      admin,
      createdAt: new Date().toISOString(),
    }),
    { mode: 0o600 },
  );

  const { command, args, cwd } = apiCommand();
  console.log(
    `${INSTANCE.label} starting on ${API_HOST}:${INSTANCE.port} (${args[0] === 'run' ? 'dotnet run' : 'Release build'}).`,
  );

  const startedAt = Date.now();
  let phase = 'spawn';
  let stopSignal = null;
  let finished = false;

  const report = (result, code, signal) => {
    const line = formatDiagnostic({
      label: INSTANCE.label,
      phase,
      result,
      code,
      signal,
      elapsedMs: Date.now() - startedAt,
      deadlineMs: HEALTH_DEADLINE_MS,
    });
    if (result === 'failed') {
      console.error(line);
    } else {
      console.log(line);
    }
  };

  const child = spawn(command, args, {
    cwd,
    env: apiEnvironment(admin, newKey(), newKey()),
    stdio: ['ignore', 'inherit', 'inherit'],
  });

  const stop = (signal) => {
    if (child.exitCode === null && child.signalCode === null) {
      child.kill(signal);
    }
  };

  let poll;
  let deadline;
  const stopWaiting = () => {
    clearInterval(poll);
    clearTimeout(deadline);
  };

  const fail = (code, signal) => {
    if (finished) {
      return;
    }
    finished = true;
    stopWaiting();
    report('failed', code, signal);
    stop('SIGTERM');
    process.exit(failureExitCode(code));
  };

  child.on('spawn', () => {
    if (phase === 'spawn') {
      phase = 'health';
    }
  });

  poll = setInterval(async () => {
    if (phase === 'health' && (await isReady()) && phase === 'health') {
      phase = 'run';
      stopWaiting();
      console.log(`${INSTANCE.label} ready.`);
    }
  }, HEALTH_POLL_MS);

  deadline = setTimeout(() => {
    if (phase === 'spawn' || phase === 'health') {
      console.error(`${INSTANCE.label} did not answer /health/ready in time.`);
      fail(null, null);
    }
  }, HEALTH_DEADLINE_MS);

  for (const signal of ['SIGINT', 'SIGTERM', 'SIGHUP']) {
    process.on(signal, () => {
      stopSignal ??= signal;
      phase = 'shutdown';
      stopWaiting();
      stop(signal);
    });
  }
  process.on('exit', () => stop('SIGTERM'));

  child.on('error', (error) => {
    console.error(
      `E2E API could not start: ${error.code ?? error.name}. Is the .NET 10 SDK installed?`,
    );
    fail(null, null);
  });

  child.on('exit', (code, signal) => {
    if (finished) {
      return;
    }
    if (phase === 'shutdown') {
      finished = true;
      stopWaiting();
      report('stopped', code, signal ?? stopSignal);
      process.exit(0);
    }
    if (phase !== 'run') {
      console.error(
        `${INSTANCE.label} exited before /health/ready answered. ` +
          'Configuration problems, if any, are listed above by key name.',
      );
    }
    fail(code, signal);
  });
}

main();
