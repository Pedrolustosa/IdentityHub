import { expect, test } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { DOCUMENTED_CSP_BLOCK } from '../support/csp';
import { DEPLOYMENT_DOC } from '../support/env.mjs';
import { base32Decode, hotp, totp } from '../support/totp';

const RFC_6238_SECRET = Buffer.from('12345678901234567890', 'ascii');

test.describe('support helpers', () => {
  for (const [seconds, code] of [
    [59, '94287082'],
    [1111111109, '07081804'],
    [1111111111, '14050471'],
    [1234567890, '89005924'],
    [2000000000, '69279037'],
    [20000000000, '65353130'],
  ] as const) {
    test(`TOTP matches the RFC 6238 SHA-1 vector at T=${seconds}`, () => {
      expect(totp(RFC_6238_SECRET, seconds * 1000, 8)).toBe(code);
    });
  }

  test('HOTP matches the RFC 4226 vectors', () => {
    const expected = ['755224', '287082', '359152', '969429', '338314'];
    expect(expected.map((_, counter) => hotp(RFC_6238_SECRET, counter))).toEqual(expected);
  });

  test('base32 decodes an authenticator key with spaces and lowercase', () => {
    expect(base32Decode('gezd gnbv gy3t qojq gezd gnbv gy3t qojq').toString('ascii')).toBe(
      '12345678901234567890',
    );
  });

  test('the CSP served to the client is the one documented in docs/deployment.md', () => {
    const doc = readFileSync(DEPLOYMENT_DOC, 'utf8').replace(/\r\n/g, '\n');
    expect(doc).toContain(`\`\`\`\n${DOCUMENTED_CSP_BLOCK}\n\`\`\``);
  });
});
