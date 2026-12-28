import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, statSync } from "node:fs";
import { dirname, extname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const GUIDE = "docs/deployment.md";
const API_ORIGIN = "https://api.example.test";
const CSP_EXAMPLES = {
  "docs/examples/nginx.conf": /Content-Security-Policy "([^"]+)"/,
  "docs/examples/Caddyfile": /Content-Security-Policy "([^"]+)"/,
  "docs/examples/web.config": /name="Content-Security-Policy" value="([^"]+)"/,
};

function read(path) {
  return readFileSync(path, "utf8").replace(/\r\n/g, "\n");
}

function withoutFences(markdown) {
  return markdown.replace(/^( *)(`{3,}|~{3,})[^\n]*\n[\s\S]*?^ *\2 *$/gm, "");
}

function withoutTags(text) {
  let current = text;
  let previous;

  do {
    previous = current;
    current = previous.replace(/<[^>]+>/g, "");
  } while (current !== previous);

  return current;
}

export function slug(heading) {
  return withoutTags(heading.replace(/!?\[([^\]]*)\]\([^)]*\)/g, "$1"))
    .trim()
    .toLowerCase()
    .replace(/[^\p{L}\p{M}\p{N}\p{Pc}\- ]/gu, "")
    .replace(/ /g, "-");
}

export function anchors(markdown) {
  const text = withoutFences(markdown);
  const found = new Set();
  const seen = new Map();

  for (const [, heading] of text.matchAll(/^ {0,3}#{1,6} +(.+?)(?: +#+)? *$/gm)) {
    const base = slug(heading);
    const count = seen.get(base) ?? 0;
    seen.set(base, count + 1);
    found.add(count === 0 ? base : `${base}-${count}`);
  }

  for (const [, id] of text.matchAll(/<[a-z]+[^>]*\s(?:id|name)="([^"]+)"/gi)) {
    found.add(id);
  }

  return found;
}

export function links(markdown) {
  const text = withoutFences(markdown).replace(/(`+)(?!`)[^\n]*?[^`]\1(?!`)/g, (code) =>
    " ".repeat(code.length),
  );

  return [
    ...text.matchAll(/\]\(\s*<?([^)\s>]+)>?(?:\s+"[^"]*")?\s*\)/g),
    ...text.matchAll(/^ {0,3}\[[^\]]+\]:\s*<?([^\s>]+)>?/gm),
    ...text.matchAll(/<(?:a|img)\b[^>]*\s(?:href|src)="([^"]+)"/gi),
  ]
    .map(([, target]) => target)
    .filter((target) => !/^(?:[a-z][a-z0-9+.-]*:|\/\/)/i.test(target));
}

export function checkLinks(root, files) {
  const cache = new Map();
  const problems = [];
  let count = 0;

  const anchorsOf = (path) => {
    if (!cache.has(path)) {
      cache.set(path, anchors(read(path)));
    }
    return cache.get(path);
  };

  for (const file of files) {
    const source = resolve(root, file);

    for (const link of links(read(source))) {
      count += 1;
      const [path, fragment] = decodeURIComponent(link).split("#", 2);
      const target = path === "" ? source : resolve(dirname(source), path);

      if (!existsSync(target)) {
        problems.push(`${file}: ${link} does not exist`);
      } else if (
        fragment &&
        statSync(target).isFile() &&
        extname(target).toLowerCase() === ".md" &&
        !anchorsOf(target).has(fragment)
      ) {
        problems.push(`${file}: ${link} has no such heading`);
      }
    }
  }

  return { count, problems };
}

export function checkCsp(root) {
  const block = /```\n(default-src [\s\S]*?)\n```/.exec(read(join(root, GUIDE)))?.[1];

  if (block === undefined) {
    return [`${GUIDE}: the CSP baseline was not found`];
  }

  const expected = block.replaceAll("<API_ORIGIN>", API_ORIGIN).replaceAll("\n", " ");

  return Object.entries(CSP_EXAMPLES)
    .filter(([file, pattern]) => pattern.exec(read(join(root, file)))?.[1] !== expected)
    .map(([file]) => `${file}: the CSP differs from the baseline in ${GUIDE}`);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const root = resolve(dirname(fileURLToPath(import.meta.url)), "../..");
  const files = execFileSync(
    "git",
    ["ls-files", "-z", "--cached", "--others", "--exclude-standard", "*.md"],
    { cwd: root, encoding: "utf8" },
  )
    .split("\0")
    .filter((file) => file !== "" && existsSync(join(root, file)));
  const { count, problems } = checkLinks(root, files);
  const all = [...problems, ...checkCsp(root)];

  for (const problem of all) {
    console.error(`::error::${problem}`);
  }

  console.log(`${files.length} Markdown files, ${count} local links, ${all.length} problems.`);
  process.exitCode = all.length === 0 ? 0 : 1;
}
