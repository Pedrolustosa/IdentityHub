import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { after, describe, test } from "node:test";
import {
  API_SETTINGS,
  MIGRATIONS_DIR,
  OPENAPI_SNAPSHOT,
  collectChanges,
  diffKeys,
  flattenKeys,
  migrationNames,
  renderBlock,
} from "./release-notes.mjs";

const roots = [];

after(() => {
  for (const root of roots) {
    rmSync(root, { recursive: true, force: true });
  }
});

function repository() {
  const root = mkdtempSync(join(tmpdir(), "release-notes-"));
  roots.push(root);
  const git = (...args) =>
    execFileSync("git", args, { cwd: root, encoding: "utf8", stdio: "pipe" });
  const write = (path, content) => {
    mkdirSync(dirname(join(root, path)), { recursive: true });
    writeFileSync(join(root, path), content);
  };
  const commit = (message) => {
    git("add", "-A");
    git(
      "-c",
      "user.name=test",
      "-c",
      "user.email=test@example.test",
      "commit",
      "-q",
      "-m",
      message,
    );
  };
  git("init", "-q");
  return { root, git, write, commit };
}

describe("flattenKeys", () => {
  test("joins sections with a colon and keeps arrays and empty objects as keys", () => {
    assert.deepEqual(
      flattenKeys({
        Jwt: { Key: "", PreviousKeys: [{ Key: "x" }] },
        Cors: { Origins: [] },
        Empty: {},
      }),
      ["Jwt:Key", "Jwt:PreviousKeys", "Cors:Origins", "Empty"],
    );
  });
});

describe("diffKeys", () => {
  test("lists added and removed key names only, ignoring case", () => {
    const before = { Jwt: { Key: "old-value" }, Legacy: { Flag: true } };
    const after = {
      jwt: { key: "new-value" },
      Telemetry: { Enabled: false, Otlp: { Endpoint: "x" } },
    };
    const diff = diffKeys(before, after);
    assert.deepEqual(diff, {
      added: ["Telemetry:Enabled", "Telemetry:Otlp:Endpoint"],
      removed: ["Legacy:Flag"],
    });
    assert.ok(!JSON.stringify(diff).includes("value"));
  });
});

describe("migrationNames", () => {
  test("keeps migration names and drops designer and snapshot files", () => {
    assert.deepEqual(
      migrationNames([
        `${MIGRATIONS_DIR}/20270101000000_AddThing.cs`,
        `${MIGRATIONS_DIR}/20270101000000_AddThing.Designer.cs`,
        `${MIGRATIONS_DIR}/AppDbContextModelSnapshot.cs`,
        `${MIGRATIONS_DIR}/20261231000000_Earlier.cs`,
      ]),
      ["20261231000000_Earlier", "20270101000000_AddThing"],
    );
  });
});

describe("renderBlock", () => {
  test("says when there is no previous tag", () => {
    assert.match(
      renderBlock({ previous: "" }),
      /Primeira versão: não há tag anterior/,
    );
  });

  test("reports an unchanged release", () => {
    const block = renderBlock({
      previous: "v1.0.0",
      openApiChanged: false,
      migrations: [],
      added: [],
      removed: [],
    });
    assert.match(block, /Comparado com `v1\.0\.0`/);
    assert.match(block, /sem mudança no snapshot/);
    assert.match(block, /Migrations:\*\* nenhuma nova/);
    assert.match(block, /appsettings\.json`:\*\* nenhuma/);
  });

  test("lists contract, migration and key changes", () => {
    const block = renderBlock({
      previous: "v1.0.0",
      openApiChanged: true,
      migrations: ["20270101000000_AddThing"],
      added: ["Telemetry:Enabled"],
      removed: ["Legacy:Flag"],
    });
    assert.match(
      block,
      /snapshot `docs\/openapi\/identityhub\.v1\.json` mudou/,
    );
    assert.match(
      block,
      /Migrations novas \(1\)[\s\S]*`20270101000000_AddThing`/,
    );
    assert.match(block, /Chaves novas[\s\S]*`Telemetry:Enabled`/);
    assert.match(block, /Chaves removidas[\s\S]*`Legacy:Flag`/);
  });
});

describe("collectChanges", () => {
  test("compares the previous tag with HEAD", () => {
    const repo = repository();
    repo.write(OPENAPI_SNAPSHOT, '{"paths":{}}');
    repo.write(API_SETTINGS, JSON.stringify({ Jwt: { Key: "" } }));
    repo.write(`${MIGRATIONS_DIR}/20261211015832_InitialCreate.cs`, "");
    repo.commit("first");
    repo.git("tag", "v1.0.0");
    repo.write(OPENAPI_SNAPSHOT, '{"paths":{"/x":{}}}');
    repo.write(
      API_SETTINGS,
      JSON.stringify({ Jwt: { Key: "" }, Telemetry: { Enabled: false } }),
    );
    repo.write(`${MIGRATIONS_DIR}/20270101000000_AddThing.cs`, "");
    repo.write(`${MIGRATIONS_DIR}/20270101000000_AddThing.Designer.cs`, "");
    repo.commit("second");

    assert.deepEqual(collectChanges("v1.0.0", "HEAD", repo.root), {
      previous: "v1.0.0",
      openApiChanged: true,
      migrations: ["20270101000000_AddThing"],
      added: ["Telemetry:Enabled"],
      removed: [],
    });
  });

  test("reports no change when nothing relevant moved", () => {
    const repo = repository();
    repo.write(OPENAPI_SNAPSHOT, "{}");
    repo.write(API_SETTINGS, "{}");
    repo.commit("first");
    repo.git("tag", "v1.0.0");
    repo.write("README.md", "docs");
    repo.commit("second");

    assert.deepEqual(collectChanges("v1.0.0", "HEAD", repo.root), {
      previous: "v1.0.0",
      openApiChanged: false,
      migrations: [],
      added: [],
      removed: [],
    });
  });

  test("returns only the empty previous tag for the first release", () => {
    assert.deepEqual(collectChanges(""), { previous: "" });
  });
});
