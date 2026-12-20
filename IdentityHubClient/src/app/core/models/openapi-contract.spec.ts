import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import ts from 'typescript';

interface OpenApiDocument {
  components: { schemas: Record<string, { properties?: Record<string, unknown> }> };
}

interface ClientModel {
  name: string;
  file: string;
  properties: string[];
}

const MODELS_DIR = join(process.cwd(), 'src', 'app', 'core', 'models');
const SNAPSHOT = join(process.cwd(), '..', 'docs', 'openapi', 'identityhub.v1.json');
const SCHEMA_SUFFIXES = ['', 'Dto', 'Response'];

const EXCEPTIONS: Record<string, string> = {};

const WITHOUT_SCHEMA = [
  'AccessRequestFilters',
  'AuditFilters',
  'ChatMessage',
  'CreateAccessRequest',
  'LanguageOption',
  'PagedResponse',
  'PickedUser',
  'RoleFormRequest',
  'UserListFilter',
];

function readModels(): ClientModel[] {
  return readdirSync(MODELS_DIR)
    .filter((file) => file.endsWith('.models.ts'))
    .flatMap((file) => {
      const source = ts.createSourceFile(
        file,
        readFileSync(join(MODELS_DIR, file), 'utf8'),
        ts.ScriptTarget.Latest,
        true,
      );
      return source.statements.filter(ts.isInterfaceDeclaration).map((declaration) => ({
        name: declaration.name.text,
        file,
        properties: declaration.members
          .filter(ts.isPropertySignature)
          .map((member) => member.name.getText(source)),
      }));
    });
}

function schemaFor(name: string, schemas: OpenApiDocument['components']['schemas']): string[] {
  return SCHEMA_SUFFIXES.map((suffix) => name + suffix).filter((candidate) => candidate in schemas);
}

describe('client models and the OpenAPI contract', () => {
  const document = JSON.parse(readFileSync(SNAPSHOT, 'utf8')) as OpenApiDocument;
  const schemas = document.components.schemas;
  const models = readModels();

  it('reads the client models and the snapshot', () => {
    expect(models.length).toBeGreaterThan(0);
    expect(Object.keys(schemas).length).toBeGreaterThan(0);
  });

  it('declares only properties that exist in the matching schema', () => {
    const problems = models
      .filter((model) => !(model.name in EXCEPTIONS))
      .flatMap((model) => {
        const [schema, ...others] = schemaFor(model.name, schemas);
        if (!schema || others.length > 0) {
          return [];
        }
        const known = Object.keys(schemas[schema].properties ?? {});
        return model.properties
          .filter((property) => !known.includes(property))
          .map((property) => `${model.file}: ${model.name}.${property} is not in ${schema}`);
      });

    expect(problems).toEqual([]);
  });

  it('keeps the list of models without a schema explicit', () => {
    const unmatched = models
      .filter((model) => schemaFor(model.name, schemas).length !== 1)
      .map((model) => model.name)
      .sort();

    expect(unmatched).toEqual([...WITHOUT_SCHEMA].sort());
  });
});
