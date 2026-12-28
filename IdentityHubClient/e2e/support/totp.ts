import { createHmac } from 'node:crypto';

const BASE32 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';

export function base32Decode(input: string): Buffer {
  const clean = input.replace(/[\s-]/g, '').replace(/=+$/, '').toUpperCase();
  let bits = 0;
  let value = 0;
  const bytes: number[] = [];
  for (const char of clean) {
    const index = BASE32.indexOf(char);
    if (index < 0) {
      throw new Error('Invalid base32 character in the authenticator key.');
    }
    value = (value << 5) | index;
    bits += 5;
    if (bits >= 8) {
      bytes.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }
  return Buffer.from(bytes);
}

export function hotp(secret: Buffer, counter: number, digits = 6, algorithm = 'sha1'): string {
  const message = Buffer.alloc(8);
  message.writeBigUInt64BE(BigInt(counter));
  const digest = createHmac(algorithm, secret).update(message).digest();
  const offset = digest[digest.length - 1]! & 0x0f;
  const binary = digest.readUInt32BE(offset) & 0x7fffffff;
  return String(binary % 10 ** digits).padStart(digits, '0');
}

export function totp(secret: Buffer, timeMs = Date.now(), digits = 6, stepSeconds = 30): string {
  return hotp(secret, Math.floor(timeMs / 1000 / stepSeconds), digits);
}

const STEP_MS = 30_000;
const TOLERANCE_STEPS = 1;
const lastSteps = new Map<string, number>();

export async function unusedCode(secret: Buffer): Promise<string> {
  const id = secret.toString('hex');
  const step = Math.max(Math.floor(Date.now() / STEP_MS), (lastSteps.get(id) ?? 0) + 1);
  lastSteps.set(id, step);
  const wait = (step - TOLERANCE_STEPS) * STEP_MS - Date.now();
  if (wait > 0) {
    await new Promise((resolve) => setTimeout(resolve, wait + 100));
  }
  return hotp(secret, step);
}

export function wrongCode(secret: Buffer): string {
  const step = Math.floor(Date.now() / STEP_MS);
  const near = [-2, -1, 0, 1, 2, 3].map((offset) => hotp(secret, step + offset));
  return ['000000', '111111', '222222', '333333', '444444', '555555', '666666'].find(
    (code) => !near.includes(code),
  )!;
}
