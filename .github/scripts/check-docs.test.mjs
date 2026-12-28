import assert from "node:assert/strict";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { after, beforeEach, describe, test } from "node:test";
import { anchors, checkCsp, checkLinks, links, slug } from "./check-docs.mjs";

const roots = [];
let root;

function write(path, content) {
  const full = join(root, path);
  mkdirSync(dirname(full), { recursive: true });
  writeFileSync(full, content);
}

beforeEach(() => {
  root = mkdtempSync(join(tmpdir(), "check-docs-"));
  roots.push(root);
});

after(() => {
  for (const path of roots) {
    rmSync(path, { recursive: true, force: true });
  }
});

describe("anchors", () => {
  test("follow the GitHub rules", () => {
    assert.equal(slug("Releases e implantação"), "releases-e-implantação");
    assert.equal(slug("IIS (`web.config`)"), "iis-webconfig");
    assert.equal(slug("[A link](x.md) & more"), "a-link--more");
  });

  test("drop tags, even nested or malformed ones", () => {
    assert.equal(slug('Title <a id="x"></a>'), "title");
    assert.equal(slug("a <b>c</b>"), "a-c");
    assert.equal(slug("<<b>i>text"), "itext");
    assert.equal(slug("<b<i>>text"), "text");
    assert.equal(slug("<x<<b>i>>text"), "itext");
  });

  test("number repeated headings, read ids and skip code blocks", () => {
    const found = anchors(
      '# One\n## One\n<a id="fixed"></a>\n```bash\n# not a heading\n```\n',
    );

    assert.deepEqual([...found], ["one", "one-1", "fixed"]);
  });
});

describe("links", () => {
  test("reads the local ones and skips code and external addresses", () => {
    const markdown =
      '[a](a.md) ![b](b.png) <img alt="" src="c.png"> [d](https://example.test) `[e](e.md)`\n' +
      "```\n[f](f.md)\n```\n[g](mailto:g@example.test)\n[h]: h.md\n";

    assert.deepEqual(links(markdown).sort(), ["a.md", "b.png", "c.png", "h.md"]);
  });

  test("reports missing files and headings", () => {
    write("README.md", "# Home\n[ok](docs/a.md#title) [here](#home) [x](docs/b.md) [y](docs/a.md#gone)\n");
    write("docs/a.md", "# Title\n[up](../README.md)\n");

    const { count, problems } = checkLinks(root, ["README.md", "docs/a.md"]);

    assert.equal(count, 5);
    assert.deepEqual(problems, [
      "README.md: docs/b.md does not exist",
      "README.md: docs/a.md#gone has no such heading",
    ]);
  });
});

describe("content security policy", () => {
  const policy = "default-src 'self'; img-src 'self' blob: https://api.example.test";

  beforeEach(() => {
    write("docs/deployment.md", "```\ndefault-src 'self';\nimg-src 'self' blob: <API_ORIGIN>\n```\n");
    write("docs/examples/nginx.conf", `add_header Content-Security-Policy "${policy}" always;`);
    write("docs/examples/Caddyfile", `Content-Security-Policy "${policy}"`);
    write("docs/examples/web.config", `<add name="Content-Security-Policy" value="${policy}" />`);
  });

  test("accepts equal policies", () => {
    assert.deepEqual(checkCsp(root), []);
  });

  test("reports the example that differs", () => {
    write("docs/examples/Caddyfile", "Content-Security-Policy \"default-src 'self'\"");

    assert.deepEqual(checkCsp(root), [
      "docs/examples/Caddyfile: the CSP differs from the baseline in docs/deployment.md",
    ]);
  });
});
