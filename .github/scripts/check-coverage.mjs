import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, resolve } from 'node:path';

const usage =
  'Usage: node check-coverage.mjs --floors <file> [--server <dir with *.cobertura.xml>] [--client <coverage-summary.json>]';

function parseArgs(argv) {
  const args = {};
  for (let i = 0; i < argv.length; i += 2) {
    const key = argv[i];
    const value = argv[i + 1];
    if (!key?.startsWith('--') || value === undefined) {
      throw new Error(usage);
    }
    args[key.slice(2)] = value;
  }
  if (!args.floors || (!args.server && !args.client)) {
    throw new Error(usage);
  }
  return args;
}

function findCoberturaFiles(dir) {
  const found = [];
  for (const entry of readdirSync(dir)) {
    const path = join(dir, entry);
    if (statSync(path).isDirectory()) {
      found.push(...findCoberturaFiles(path));
    } else if (entry.endsWith('.cobertura.xml')) {
      found.push(path);
    }
  }
  return found;
}

function rootAttribute(xml, name) {
  const root = xml.match(/<coverage\b[^>]*>/);
  const value = root?.[0].match(new RegExp(`\\b${name}="(\\d+)"`));
  if (!value) {
    throw new Error(`Attribute ${name} not found on the <coverage> element.`);
  }
  return Number(value[1]);
}

function serverCoverage(dir) {
  const files = findCoberturaFiles(resolve(dir));
  if (files.length === 0) {
    throw new Error(`No *.cobertura.xml file found under ${dir}.`);
  }
  const totals = { linesCovered: 0, linesValid: 0, branchesCovered: 0, branchesValid: 0 };
  for (const file of files) {
    const xml = readFileSync(file, 'utf8');
    totals.linesCovered += rootAttribute(xml, 'lines-covered');
    totals.linesValid += rootAttribute(xml, 'lines-valid');
    totals.branchesCovered += rootAttribute(xml, 'branches-covered');
    totals.branchesValid += rootAttribute(xml, 'branches-valid');
  }
  return {
    lines: percent(totals.linesCovered, totals.linesValid),
    branches: percent(totals.branchesCovered, totals.branchesValid),
  };
}

function clientCoverage(file) {
  const { total } = JSON.parse(readFileSync(resolve(file), 'utf8'));
  return {
    lines: percent(total.lines.covered, total.lines.total),
    branches: percent(total.branches.covered, total.branches.total),
  };
}

function percent(covered, valid) {
  return valid === 0 ? 100 : (covered / valid) * 100;
}

function check(name, measured, floor) {
  let ok = true;
  for (const metric of ['lines', 'branches']) {
    const value = measured[metric];
    const minimum = floor[metric];
    const passed = value >= minimum;
    ok &&= passed;
    console.log(
      `${passed ? 'OK  ' : 'FAIL'} ${name} ${metric}: measured ${value.toFixed(2)}%, floor ${minimum}%`,
    );
  }
  return ok;
}

try {
  const args = parseArgs(process.argv.slice(2));
  const floors = JSON.parse(readFileSync(resolve(args.floors), 'utf8'));
  let ok = true;
  if (args.server) {
    ok = check('server', serverCoverage(args.server), floors.server) && ok;
  }
  if (args.client) {
    ok = check('client', clientCoverage(args.client), floors.client) && ok;
  }
  if (!ok) {
    console.error('Coverage is below the floor in .github/coverage-floors.json.');
    process.exit(1);
  }
} catch (error) {
  console.error(error.message);
  process.exit(2);
}
