import { fileURLToPath } from 'node:url';

const path = (relative) => fileURLToPath(new URL(relative, import.meta.url));

export const API_HOST = '127.0.0.1';
export const API_PORT = 5099;
export const API_ORIGIN = `http://${API_HOST}:${API_PORT}`;
export const CLOSED_API_PORT = 5098;
export const CLOSED_API_ORIGIN = `http://${API_HOST}:${CLOSED_API_PORT}`;

export const CLIENT_HOST = '127.0.0.1';
export const CLIENT_PORT = 4300;
export const CLIENT_ORIGIN = `http://${CLIENT_HOST}:${CLIENT_PORT}`;

export const E2E_DIR = path('../');
export const TMP_DIR = path('../.tmp/');
export const API_DATA_DIR = path('../.tmp/api/');
export const RUN_FILE = path('../.tmp/run.json');
export const CLOSED_API_DATA_DIR = path('../.tmp/api-closed/');
export const CLOSED_RUN_FILE = path('../.tmp/run-closed.json');

export const CLIENT_DIST = path('../../dist/IdentityHubClient/browser/');
export const I18N_DIR = path('../../public/i18n/');
export const DEPLOYMENT_DOC = path('../../../docs/deployment.md');

export const API_PROJECT_DIR = path('../../../IdentityHubServer/src/IdentityHub.Api/');
export const API_RELEASE_DIR = path(
  '../../../IdentityHubServer/src/IdentityHub.Api/bin/Release/net10.0/',
);
export const API_DLL = 'IdentityHub.Api.dll';
