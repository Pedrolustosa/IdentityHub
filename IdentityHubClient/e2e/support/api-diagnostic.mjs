export const PHASES = Object.freeze(['spawn', 'health', 'run', 'shutdown']);
export const RESULTS = Object.freeze(['failed', 'stopped']);

const SIGNAL = /^SIG[A-Z0-9]{1,12}$/;

function duration(milliseconds) {
  return Number.isFinite(milliseconds) && milliseconds >= 0
    ? `${(milliseconds / 1000).toFixed(1)}s`
    : 'none';
}

export function formatDiagnostic({ label, phase, result, code, signal, elapsedMs, deadlineMs }) {
  if (!PHASES.includes(phase)) {
    throw new Error('Unknown E2E API phase.');
  }
  if (!RESULTS.includes(result)) {
    throw new Error('Unknown E2E API result.');
  }
  return [
    `${label} diagnostic:`,
    `phase=${phase}`,
    `result=${result}`,
    `exit=${Number.isInteger(code) ? code : 'none'}`,
    `signal=${typeof signal === 'string' && SIGNAL.test(signal) ? signal : 'none'}`,
    `elapsed=${duration(elapsedMs)}`,
    `deadline=${duration(deadlineMs)}`,
  ].join(' ');
}

export function failureExitCode(code) {
  return Number.isInteger(code) && code !== 0 ? code : 1;
}
