import assert from 'node:assert/strict';
import { describe, test } from 'node:test';
import { failureExitCode, formatDiagnostic } from './api-diagnostic.mjs';

const base = {
  label: 'E2E API',
  phase: 'health',
  result: 'failed',
  code: null,
  signal: null,
  elapsedMs: 170_000,
  deadlineMs: 170_000,
};

describe('formatDiagnostic', () => {
  test('a health timeout names the phase, no exit code, no signal and the deadline', () => {
    assert.equal(
      formatDiagnostic(base),
      'E2E API diagnostic: phase=health result=failed exit=none signal=none elapsed=170.0s deadline=170.0s',
    );
  });

  test('an exit during the run carries the exit code and the elapsed time', () => {
    assert.equal(
      formatDiagnostic({ ...base, phase: 'run', code: 134, elapsedMs: 42_345 }),
      'E2E API diagnostic: phase=run result=failed exit=134 signal=none elapsed=42.3s deadline=170.0s',
    );
  });

  test('a Windows exit code above 255 also shows its hexadecimal form', () => {
    assert.equal(
      formatDiagnostic({ ...base, phase: 'spawn', code: 3762504530, elapsedMs: 1_200 }),
      'E2E API diagnostic: phase=spawn result=failed exit=3762504530 (0xE0434352) signal=none elapsed=1.2s deadline=170.0s',
    );
    assert.match(formatDiagnostic({ ...base, code: 255 }), / exit=255 signal=/);
  });

  test('a clean shutdown is reported as stopped with its signal', () => {
    assert.equal(
      formatDiagnostic({ ...base, phase: 'shutdown', result: 'stopped', signal: 'SIGTERM' }),
      'E2E API diagnostic: phase=shutdown result=stopped exit=none signal=SIGTERM elapsed=170.0s deadline=170.0s',
    );
  });

  test('values that are not an exit code or a signal name are left out', () => {
    const line = formatDiagnostic({
      ...base,
      code: 'Data Source=identityhub.db',
      signal: 'Jwt__Key=abc',
      elapsedMs: Number.NaN,
    });

    assert.equal(
      line,
      'E2E API diagnostic: phase=health result=failed exit=none signal=none elapsed=none deadline=170.0s',
    );
    assert.doesNotMatch(line, /Data Source|Jwt__Key/);
  });

  test('an unknown phase or result is refused', () => {
    assert.throws(() => formatDiagnostic({ ...base, phase: 'other' }));
    assert.throws(() => formatDiagnostic({ ...base, result: 'ok' }));
  });
});

describe('failureExitCode', () => {
  test('keeps a non-zero exit code', () => {
    assert.equal(failureExitCode(3), 3);
  });

  test('turns a zero, missing or signal exit into 1', () => {
    assert.equal(failureExitCode(0), 1);
    assert.equal(failureExitCode(null), 1);
    assert.equal(failureExitCode(undefined), 1);
  });
});
