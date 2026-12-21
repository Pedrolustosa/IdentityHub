import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { basename, extname, join, relative, resolve, sep } from "node:path";
import { fileURLToPath } from "node:url";

export const API_ENTRY = "IdentityHub.Api.dll";
export const CLIENT_ENTRY = "index.html";
export const CLIENT_CONFIG = "config.json";

export const SECRET_KEYS = [
  "Jwt:Key",
  "Jwt:PreviousKeys",
  "Audit:IntegrityKey",
  "Audit:PreviousIntegrityKeys",
  "SeedAdmin:Password",
  "Email:Password",
  "DataProtection:CertificatePassword",
  "Ai:ApiKey",
];

export const FORBIDDEN_DIRECTORIES = ["keys", "uploads", "backups", "logs"];

export const FORBIDDEN_EXTENSIONS = [
  ".db",
  ".sqlite",
  ".sqlite3",
  ".pfx",
  ".p12",
  ".pem",
  ".key",
  ".log",
  ".bak",
];

export const FORBIDDEN_SUFFIXES = ["-wal", "-shm", "-journal"];

export const FORBIDDEN_NAMES = ["secrets.json", "launchSettings.json"];

export const PUBLISHED_SETTINGS = [
  "appsettings.json",
  "appsettings.Production.json",
];

export const LOCAL_ADDRESS = /(localhost|127\.0\.0\.1):[0-9]{2,5}/;

export const CLIENT_TEXT_EXTENSIONS = [".js", ".json", ".html", ".css"];

const usage =
  "Usage: node check-package.mjs [--api <published API dir>] [--client <servable client dir>]";

function parseArgs(argv) {
  const args = {};
  for (let i = 0; i < argv.length; i += 2) {
    const key = argv[i];
    const value = argv[i + 1];
    if (!["--api", "--client"].includes(key) || value === undefined) {
      throw new Error(usage);
    }
    args[key.slice(2)] = value;
  }
  if (!args.api && !args.client) {
    throw new Error(usage);
  }
  return args;
}

function listFiles(root) {
  const files = [];
  const directories = [];
  const walk = (dir) => {
    for (const entry of readdirSync(dir).sort()) {
      const path = join(dir, entry);
      if (statSync(path).isDirectory()) {
        directories.push(toRelative(root, path));
        walk(path);
      } else {
        files.push(toRelative(root, path));
      }
    }
  };
  walk(root);
  return { files, directories };
}

function toRelative(root, path) {
  return relative(root, path).split(sep).join("/");
}

function isForbiddenFile(path) {
  const name = basename(path);
  const lower = name.toLowerCase();
  if (FORBIDDEN_NAMES.some((forbidden) => forbidden.toLowerCase() === lower)) {
    return true;
  }
  if (lower === ".env" || lower.startsWith(".env.")) {
    return true;
  }
  if (
    /^appsettings\..+\.json$/i.test(name) &&
    !PUBLISHED_SETTINGS.some((allowed) => allowed.toLowerCase() === lower)
  ) {
    return true;
  }
  if (FORBIDDEN_SUFFIXES.some((suffix) => lower.endsWith(suffix))) {
    return true;
  }
  return FORBIDDEN_EXTENSIONS.includes(extname(lower));
}

function isForbiddenDirectory(path) {
  return FORBIDDEN_DIRECTORIES.includes(basename(path).toLowerCase());
}

function findValue(settings, key) {
  let current = settings;
  for (const part of key.split(":")) {
    if (
      current === null ||
      typeof current !== "object" ||
      Array.isArray(current)
    ) {
      return undefined;
    }
    const match = Object.keys(current).find(
      (name) => name.toLowerCase() === part.toLowerCase(),
    );
    if (match === undefined) {
      return undefined;
    }
    current = current[match];
  }
  return current;
}

function isFilled(value) {
  if (value === undefined || value === null) {
    return false;
  }
  if (typeof value === "string") {
    return value.trim().length > 0;
  }
  if (Array.isArray(value)) {
    return value.length > 0;
  }
  if (typeof value === "object") {
    return Object.keys(value).length > 0;
  }
  return true;
}

function readJson(path) {
  try {
    return {
      value: JSON.parse(readFileSync(path, "utf8").replace(/^\uFEFF/, "")),
    };
  } catch {
    return { error: true };
  }
}

export function checkApi(dir) {
  const root = resolve(dir);
  const findings = [];
  if (!existsSync(root) || !statSync(root).isDirectory()) {
    return [`api: directory not found: ${dir}`];
  }
  const { files, directories } = listFiles(root);
  if (!files.includes(API_ENTRY)) {
    findings.push(`api: missing ${API_ENTRY}`);
  }
  for (const directory of directories.filter(isForbiddenDirectory)) {
    findings.push(`api: forbidden directory ${directory}/`);
  }
  for (const file of files.filter(isForbiddenFile)) {
    findings.push(`api: forbidden file ${file}`);
  }
  for (const file of files.filter((path) =>
    PUBLISHED_SETTINGS.includes(path),
  )) {
    const { value, error } = readJson(join(root, file));
    if (error) {
      findings.push(`api: ${file} is not valid JSON`);
      continue;
    }
    for (const key of SECRET_KEYS) {
      if (isFilled(findValue(value, key))) {
        findings.push(`api: ${file} has a value in ${key}`);
      }
    }
  }
  return findings;
}

export function checkClient(dir) {
  const root = resolve(dir);
  const findings = [];
  if (!existsSync(root) || !statSync(root).isDirectory()) {
    return [`client: directory not found: ${dir}`];
  }
  const { files } = listFiles(root);
  if (!files.includes(CLIENT_ENTRY)) {
    findings.push(`client: missing ${CLIENT_ENTRY}`);
  }
  if (!files.includes(CLIENT_CONFIG)) {
    findings.push(`client: missing ${CLIENT_CONFIG}`);
  } else {
    const { value, error } = readJson(join(root, CLIENT_CONFIG));
    if (
      error ||
      value === null ||
      typeof value !== "object" ||
      typeof value.apiUrl !== "string"
    ) {
      findings.push(`client: ${CLIENT_CONFIG} must have a string apiUrl`);
    } else if (value.apiUrl.trim().length > 0) {
      findings.push(`client: ${CLIENT_CONFIG} apiUrl must be empty`);
    }
  }
  for (const file of files.filter((path) =>
    CLIENT_TEXT_EXTENSIONS.includes(extname(path).toLowerCase()),
  )) {
    if (LOCAL_ADDRESS.test(readFileSync(join(root, file), "utf8"))) {
      findings.push(`client: local address in ${file}`);
    }
  }
  return findings;
}

export function checkPackage({ api, client }) {
  return [
    ...(api ? checkApi(api) : []),
    ...(client ? checkClient(client) : []),
  ];
}

function main() {
  try {
    const args = parseArgs(process.argv.slice(2));
    const findings = checkPackage(args);
    if (findings.length > 0) {
      for (const finding of findings) {
        console.error(`FAIL ${finding}`);
      }
      console.error(`Package check failed with ${findings.length} finding(s).`);
      process.exit(1);
    }
    console.log(
      `OK   package check: ${[args.api && "api", args.client && "client"].filter(Boolean).join(", ")}`,
    );
  } catch (error) {
    console.error(error.message);
    process.exit(2);
  }
}

if (
  process.argv[1] &&
  resolve(process.argv[1]) === fileURLToPath(import.meta.url)
) {
  main();
}
