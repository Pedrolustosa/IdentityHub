import { execFileSync } from "node:child_process";
import { writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";

export const OPENAPI_SNAPSHOT = "docs/openapi/identityhub.v1.json";
export const MIGRATIONS_DIR =
  "IdentityHubServer/src/IdentityHub.Infrastructure/Persistence/Migrations";
export const API_SETTINGS =
  "IdentityHubServer/src/IdentityHub.Api/appsettings.json";

const usage =
  "Usage: node release-notes.mjs --output <file> [--previous <tag>] [--head <ref>]";

function parseArgs(argv) {
  const args = { previous: "", head: "HEAD" };
  for (let i = 0; i < argv.length; i += 2) {
    const key = argv[i];
    const value = argv[i + 1];
    if (
      !["--output", "--previous", "--head"].includes(key) ||
      value === undefined
    ) {
      throw new Error(usage);
    }
    args[key.slice(2)] = value;
  }
  if (!args.output) {
    throw new Error(usage);
  }
  return args;
}

export function flattenKeys(value, prefix = "") {
  if (value === null || typeof value !== "object" || Array.isArray(value)) {
    return prefix ? [prefix] : [];
  }
  const keys = Object.keys(value);
  if (keys.length === 0) {
    return prefix ? [prefix] : [];
  }
  return keys.flatMap((key) =>
    flattenKeys(value[key], prefix ? `${prefix}:${key}` : key),
  );
}

export function diffKeys(before, after) {
  const old = new Set(flattenKeys(before).map((key) => key.toLowerCase()));
  const current = new Set(flattenKeys(after).map((key) => key.toLowerCase()));
  return {
    added: flattenKeys(after)
      .filter((key) => !old.has(key.toLowerCase()))
      .sort(),
    removed: flattenKeys(before)
      .filter((key) => !current.has(key.toLowerCase()))
      .sort(),
  };
}

export function migrationNames(paths) {
  return paths
    .map((path) => path.split("/").pop())
    .filter(
      (name) => /^\d{14}_\w+\.cs$/.test(name) && !name.endsWith(".Designer.cs"),
    )
    .map((name) => name.slice(0, -".cs".length))
    .sort();
}

function list(items) {
  return items.map((item) => `  - \`${item}\``).join("\n");
}

export function renderBlock(changes) {
  const lines = ["## Mudanças de contrato e de dados", ""];
  if (!changes.previous) {
    lines.push(
      "Primeira versão: não há tag anterior para comparar. Siga o roteiro completo de implantação.",
    );
    return `${lines.join("\n")}\n`;
  }
  lines.push(`Comparado com \`${changes.previous}\`.`, "");
  lines.push(
    changes.openApiChanged
      ? `- **Contrato da API:** o snapshot \`${OPENAPI_SNAPSHOT}\` mudou. Revise os clientes antes de implantar.`
      : "- **Contrato da API:** sem mudança no snapshot do OpenAPI.",
  );
  if (changes.migrations.length > 0) {
    lines.push(
      `- **Migrations novas (${changes.migrations.length}):** aplicadas na subida. Faça o backup do banco antes.`,
      list(changes.migrations),
    );
  } else {
    lines.push("- **Migrations:** nenhuma nova.");
  }
  if (changes.added.length > 0) {
    lines.push(
      `- **Chaves novas em \`appsettings.json\` (${changes.added.length}):** confira o valor no ambiente.`,
      list(changes.added),
    );
  } else {
    lines.push("- **Chaves novas em `appsettings.json`:** nenhuma.");
  }
  if (changes.removed.length > 0) {
    lines.push(
      `- **Chaves removidas de \`appsettings.json\` (${changes.removed.length}):**`,
      list(changes.removed),
    );
  }
  return `${lines.join("\n")}\n`;
}

function git(args, cwd) {
  return execFileSync("git", args, {
    cwd,
    encoding: "utf8",
    stdio: ["ignore", "pipe", "pipe"],
  });
}

function changed(previous, head, path, cwd) {
  try {
    git(["diff", "--quiet", previous, head, "--", path], cwd);
    return false;
  } catch (error) {
    if (error.status === 1) {
      return true;
    }
    throw new Error(`git diff failed for ${path}.`);
  }
}

function settingsAt(ref, cwd) {
  try {
    return JSON.parse(
      git(["show", `${ref}:${API_SETTINGS}`], cwd).replace(/^\uFEFF/, ""),
    );
  } catch {
    return {};
  }
}

export function collectChanges(previous, head = "HEAD", cwd = process.cwd()) {
  if (!previous) {
    return { previous: "" };
  }
  const added = git(
    [
      "diff",
      "--name-only",
      "--diff-filter=A",
      previous,
      head,
      "--",
      MIGRATIONS_DIR,
    ],
    cwd,
  )
    .split("\n")
    .filter(Boolean);
  return {
    previous,
    openApiChanged: changed(previous, head, OPENAPI_SNAPSHOT, cwd),
    migrations: migrationNames(added),
    ...diffKeys(settingsAt(previous, cwd), settingsAt(head, cwd)),
  };
}

function main() {
  try {
    const args = parseArgs(process.argv.slice(2));
    const block = renderBlock(collectChanges(args.previous, args.head));
    writeFileSync(resolve(args.output), block);
    console.log(block);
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
