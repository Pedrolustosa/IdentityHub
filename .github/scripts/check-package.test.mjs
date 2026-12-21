import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { after, beforeEach, describe, test } from "node:test";
import { fileURLToPath } from "node:url";
import {
  SECRET_KEYS,
  checkApi,
  checkClient,
  checkPackage,
} from "./check-package.mjs";

const script = join(
  dirname(fileURLToPath(import.meta.url)),
  "check-package.mjs",
);
const roots = [];
let api;
let client;

function write(root, path, content = "") {
  const full = join(root, path);
  mkdirSync(dirname(full), { recursive: true });
  writeFileSync(full, content);
}

function emptySettings() {
  return {
    Jwt: { Key: "", KeyId: "k1", PreviousKeys: [] },
    Audit: { IntegrityKey: "", PreviousIntegrityKeys: [] },
    SeedAdmin: { Email: "", Password: "" },
    Email: { Username: "", Password: "" },
    DataProtection: { CertificatePath: "", CertificatePassword: "" },
    Ai: { Provider: "Disabled" },
  };
}

function settingsWith(key, value) {
  const settings = emptySettings();
  const [section, name] = key.split(":");
  settings[section] ??= {};
  settings[section][name] = value;
  return JSON.stringify(settings);
}

function run(...args) {
  try {
    return {
      code: 0,
      output: execFileSync(process.execPath, [script, ...args], {
        encoding: "utf8",
        stdio: "pipe",
      }),
    };
  } catch (error) {
    return { code: error.status, output: `${error.stdout}${error.stderr}` };
  }
}

beforeEach(() => {
  const root = mkdtempSync(join(tmpdir(), "check-package-"));
  roots.push(root);
  api = join(root, "api");
  client = join(root, "client");
  write(api, "IdentityHub.Api.dll");
  write(api, "IdentityHub.Api.pdb");
  write(api, "appsettings.json", JSON.stringify(emptySettings()));
  write(
    api,
    "appsettings.Production.json",
    '{"Logging":{"LogLevel":{"Default":"Warning"}}}',
  );
  write(api, "runtimes/linux-x64/native/libe_sqlite3.so");
  write(api, "VERSION", "1.2.3\n");
  write(client, "index.html", "<!doctype html><html></html>");
  write(client, "config.json", '{ "apiUrl": "" }');
  write(
    client,
    "main-ABC.js",
    'const hint="HTTPS required, except http://localhost and http://127.0.0.1";',
  );
  write(client, "styles.css", "body{margin:0}");
  write(client, "VERSION", "1.2.3\n");
});

after(() => {
  for (const root of roots) {
    rmSync(root, { recursive: true, force: true });
  }
});

describe("valid packages", () => {
  test("pass without findings", () => {
    assert.deepEqual(checkPackage({ api, client }), []);
  });

  test("exit with zero from the command line", () => {
    const result = run("--api", api, "--client", client);
    assert.equal(result.code, 0);
    assert.match(result.output, /OK\s+package check: api, client/);
  });
});

describe("rule 1: forbidden files and directories in the API", () => {
  for (const path of [
    "appsettings.Development.json",
    "appsettings.Staging.json",
    "app.db",
    "app.db-wal",
    "app.db-shm",
    "identity.sqlite",
    "identity.sqlite3",
    "certs/dataprotection.pfx",
    "oidc-signing.pem",
    "tls.key",
    ".env",
    ".env.production",
    "secrets.json",
    "logs/api.log",
  ]) {
    test(`rejects ${path}`, () => {
      write(api, path);
      assert.ok(
        checkApi(api).some((finding) =>
          finding.includes(path.split("/").pop()),
        ),
      );
    });
  }

  for (const directory of [
    "keys",
    "keys/dataprotection",
    "uploads/avatars",
    "backups",
  ]) {
    test(`rejects the ${directory} directory`, () => {
      write(api, `${directory}/file.json`, "{}");
      assert.ok(
        checkApi(api).includes(
          `api: forbidden directory ${directory.split("/")[0]}/`,
        ),
      );
    });
  }

  test("keeps the production settings and the native SQLite library", () => {
    assert.deepEqual(checkApi(api), []);
  });
});

describe("rule 2: secret keys in the API settings", () => {
  for (const key of SECRET_KEYS) {
    test(`rejects a value in ${key}`, () => {
      const filled = "a".repeat(12);
      write(
        api,
        "appsettings.json",
        settingsWith(
          key,
          key.startsWith("Jwt:Previous") || key.startsWith("Audit:Previous")
            ? [{ KeyId: "old", Key: filled }]
            : filled,
        ),
      );
      assert.deepEqual(checkApi(api), [
        `api: appsettings.json has a value in ${key}`,
      ]);
    });
  }

  test("matches keys without regard to case", () => {
    write(
      api,
      "appsettings.json",
      JSON.stringify({ jwt: { key: "b".repeat(12) } }),
    );
    assert.deepEqual(checkApi(api), [
      "api: appsettings.json has a value in Jwt:Key",
    ]);
  });

  test("checks the production settings too", () => {
    write(
      api,
      "appsettings.Production.json",
      settingsWith("Email:Password", "b".repeat(12)),
    );
    assert.deepEqual(checkApi(api), [
      "api: appsettings.Production.json has a value in Email:Password",
    ]);
  });

  test("accepts whitespace as empty", () => {
    write(api, "appsettings.json", settingsWith("Jwt:Key", "   "));
    assert.deepEqual(checkApi(api), []);
  });

  test("reports settings that are not JSON", () => {
    write(api, "appsettings.json", "{ not json");
    assert.deepEqual(checkApi(api), [
      "api: appsettings.json is not valid JSON",
    ]);
  });

  test("never prints the secret value", () => {
    const marker = "z".repeat(24);
    write(api, "appsettings.json", settingsWith("Audit:IntegrityKey", marker));
    const result = run("--api", api);
    assert.equal(result.code, 1);
    assert.match(
      result.output,
      /appsettings\.json has a value in Audit:IntegrityKey/,
    );
    assert.ok(!result.output.includes(marker));
  });
});

describe("rule 3: local addresses in the client", () => {
  for (const [file, content] of [
    ["main-XYZ.js", 'fetch("http://localhost:5001/api")'],
    ["chunk.js", 'const api="https://127.0.0.1:5001"'],
    ["index.html", '<!doctype html><link href="http://localhost:4200/x.css">'],
    ["styles.css", "a{background:url(http://localhost:8080/a.png)}"],
    ["i18n/en.json", '{"api":"localhost:5000"}'],
  ]) {
    test(`rejects ${file}`, () => {
      write(client, file, content);
      assert.deepEqual(checkClient(client), [
        `client: local address in ${file}`,
      ]);
    });
  }

  test("ignores local host names without a port", () => {
    assert.deepEqual(checkClient(client), []);
  });
});

describe("rule 4: client config.json", () => {
  test("rejects a filled apiUrl", () => {
    write(client, "config.json", '{ "apiUrl": "https://api.example.test" }');
    assert.deepEqual(checkClient(client), [
      "client: config.json apiUrl must be empty",
    ]);
  });

  test("rejects a missing apiUrl", () => {
    write(client, "config.json", "{}");
    assert.deepEqual(checkClient(client), [
      "client: config.json must have a string apiUrl",
    ]);
  });

  test("rejects a missing config.json", () => {
    rmSync(join(client, "config.json"));
    assert.deepEqual(checkClient(client), ["client: missing config.json"]);
  });
});

describe("rule 5: entry points", () => {
  test("rejects a client without index.html", () => {
    rmSync(join(client, "index.html"));
    assert.deepEqual(checkClient(client), ["client: missing index.html"]);
  });

  test("rejects an API without the main DLL", () => {
    rmSync(join(api, "IdentityHub.Api.dll"));
    assert.deepEqual(checkApi(api), ["api: missing IdentityHub.Api.dll"]);
  });

  test("rejects a directory that does not exist", () => {
    assert.deepEqual(checkPackage({ api: join(api, "missing") }), [
      `api: directory not found: ${join(api, "missing")}`,
    ]);
  });
});

describe("command line", () => {
  test("fails with exit code 1 and lists every finding", () => {
    write(api, "appsettings.Development.json", "{}");
    write(client, "config.json", '{ "apiUrl": "https://api.example.test" }');
    const result = run("--api", api, "--client", client);
    assert.equal(result.code, 1);
    assert.match(
      result.output,
      /FAIL api: forbidden file appsettings\.Development\.json/,
    );
    assert.match(
      result.output,
      /FAIL client: config\.json apiUrl must be empty/,
    );
    assert.match(result.output, /2 finding\(s\)/);
  });

  test("fails with exit code 2 without arguments", () => {
    assert.equal(run().code, 2);
  });
});
