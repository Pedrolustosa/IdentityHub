# Qualidade

[← Voltar ao README](../README.md)

Como rodar e manter as verificações que o CI exige: formatação, lint, cobertura, contrato da API, restore travado e Actions fixadas.

- [O que o CI verifica](#o-que-o-ci-verifica)
- [Rodar localmente](#rodar-localmente)
- [Cobertura e pisos](#cobertura-e-pisos)
- [Contrato OpenAPI](#contrato-openapi)
- [Lockfiles](#lockfiles)
- [Actions fixadas por SHA](#actions-fixadas-por-sha)
- [Dívidas conhecidas](#dívidas-conhecidas)

## O que o CI verifica

| Parte | Verificação | Falha quando |
|---|---|---|
| Servidor | `dotnet restore --locked-mode` | Um `packages.lock.json` está desatualizado |
| Servidor | `dotnet format --verify-no-changes` | Algum arquivo está fora do padrão |
| Servidor | `dotnet build -c Release` | Há qualquer aviso de compilação (`TreatWarningsAsErrors`) |
| Servidor | `dotnet test` com cobertura | Um teste falha, inclusive o do snapshot OpenAPI |
| Cliente | `npm run lint` | Há qualquer erro ou aviso do ESLint |
| Cliente | `npm run format:check` | Algum arquivo está fora do padrão do Prettier |
| Cliente | `npm run test:coverage` | Um teste falha |
| Cliente | `check-package.mjs --client` sobre o build de produção | Falta `index.html` ou `config.json`, `apiUrl` está preenchido ou há endereço local com porta |
| Ambos | `check-coverage.mjs` | A cobertura de linhas ou de ramos fica abaixo do piso |
| Scripts | `node --test` nos `*.test.mjs` de `.github/scripts` | Um teste dos scripts do pipeline falha |

O workflow de release roda tudo isso e, sobre os dois pacotes, `check-package.mjs --api --client` (ver [Releases e implantação](deployment.md#releases-e-implantação)).

Os avisos de vulnerabilidade de pacote (`NU1901` a `NU1904`) não derrubam o build: quem trata deles é o Dependency Review e o Dependabot.

## Rodar localmente

Servidor, em `IdentityHubServer`:

```bash
dotnet restore --locked-mode
dotnet format --verify-no-changes --no-restore   # sem --verify-no-changes, corrige
dotnet build -c Release --no-restore
dotnet test -c Release --no-build --collect "Code Coverage" --settings coverage.runsettings --results-directory ./coverage
node ../.github/scripts/check-coverage.mjs --floors ../.github/coverage-floors.json --server coverage
```

Cliente, em `IdentityHubClient`:

```bash
npm ci
npm run lint
npm run format:check     # npm run format corrige
npm run test:coverage
node ../.github/scripts/check-coverage.mjs --floors ../.github/coverage-floors.json --client coverage/IdentityHubClient/coverage-summary.json
npm run build
node ../.github/scripts/check-package.mjs --client dist/IdentityHubClient/browser
node --test "../.github/scripts/*.test.mjs"
```

O CI usa o SDK `10.0.x`. Um SDK mais novo pode emitir avisos diferentes; na dúvida, confira com um SDK 10 antes do push (ver [Requirements](deployment.md#requirements)).

## Cobertura e pisos

- **Servidor**: coletor *Code Coverage* da Microsoft, que já vem com o `Microsoft.NET.Test.Sdk`, com saída Cobertura. O `coverage.runsettings` mede só os assemblies `IdentityHub.*` da aplicação e exclui `Migrations/` e `*.Designer.cs`.
- **Cliente**: Vitest com `@vitest/coverage-v8`. Ficam fora da medição os `*.spec.ts`, `src/main.ts`, `src/testing/**` (helpers e dados de teste) e os `*.config.ts`.
- Os pisos ficam em [`.github/coverage-floors.json`](../.github/coverage-floors.json), em porcentagem de linhas e de ramos, separados para servidor e cliente. O script soma os totais dos relatórios e falha mostrando o valor medido e o piso.
- **O piso só sobe.** Quando a cobertura medida passar o piso com folga, suba o piso no mesmo pull request. Nunca baixe um piso para fazer o CI passar: escreva os testes que faltam.

## Contrato OpenAPI

O documento gerado pela API fica versionado em [`docs/openapi/identityhub.v1.json`](openapi/identityhub.v1.json), com chaves ordenadas e sem data nem versão de build. O teste `OpenApiContractTests.Snapshot_MatchesTheGeneratedDocument` compara o documento gerado com esse arquivo.

Quando uma mudança altera o contrato de propósito (rota, status, DTO, `summary`, autorização, limite), regenere o arquivo e confira o diff:

```bash
cd IdentityHubServer
UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter FullyQualifiedName~OpenApiContractTests.Snapshot_MatchesTheGeneratedDocument
```

No PowerShell: `$env:UPDATE_OPENAPI_SNAPSHOT = "1"` antes do mesmo `dotnet test`, e `Remove-Item Env:UPDATE_OPENAPI_SNAPSHOT` depois.

Os outros testes de contrato exigem, em toda operação: `summary` e `operationId` (`Controller_Action`) únicos, resposta de sucesso com schema quando há corpo, `401` e `403` quando há autorização, `429` quando há política de limite, e erros como `ProblemDetails` com `code` e `correlationId`. A lista de rotas anônimas está escrita no teste: uma rota anônima nova faz o teste falhar até alguém confirmá-la ali.

Como documentar uma action nova:

- `[EndpointSummary("...")]`, em inglês, como o resto da documentação;
- `[ProducesResponseType<T>(...)]` para o sucesso real;
- `[ProducesResponseType<ProblemDetails>(...)]` para os erros específicos dela (`404`, `409`, `503` etc.).

Os `400`, `401`, `403` e `429` gerais são acrescentados por `StandardResponsesOperationFilter`, e o cadeado por `SecurityRequirementsOperationFilter`.

No cliente, `src/app/core/models/openapi-contract.spec.ts` lê o snapshot e confere que cada propriedade declarada nas interfaces de `src/app/core/models/` existe no schema correspondente: mesmo nome, ou o nome com o sufixo `Dto` ou `Response`, quando só um deles existe. Interfaces sem schema, como filtros e tipos só da tela, ficam numa lista explícita no próprio spec.

## Lockfiles

- **Servidor**: depois de mudar uma versão em `Directory.Packages.props`, rode `dotnet restore` em `IdentityHubServer` e versione os `packages.lock.json` alterados. Se o restore não regravar um lockfile, use `dotnet restore --force-evaluate`.
- **Cliente**: use `npm install <pacote>@<versão>` e versione o `package-lock.json`. No CI, e para reproduzir um build, use sempre `npm ci`.
- Não há `global.json`, por escolha do projeto. O que garante a reprodutibilidade são os lockfiles e o restore travado.

## Actions fixadas por SHA

Toda Action dos workflows é referenciada pelo SHA do commit, com a versão num comentário:

```yaml
- uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
```

O Dependabot (`github-actions`, semanal) atualiza o SHA e o comentário juntos. Para atualizar à mão, resolva o SHA da tag pela fonte, sem copiar de terceiros:

```bash
git ls-remote https://github.com/actions/checkout refs/tags/v7.0.1 'refs/tags/v7.0.1^{}'
```

Se a tag for anotada, use o SHA da linha `^{}`, que é o do commit.

## Dívidas conhecidas

- **Regras de lint**: todas as regras ativas (`recommended` do TypeScript, `tsRecommended`, `templateRecommended`, `templateAccessibility`, `prefer-on-push-component-change-detection` e `prefer-standalone`) estão sem violações. Nenhuma regra foi desligada, não há `eslint-disable` e o build do servidor não tem `NoWarn`.
- **Angular 22.3.4**: os pacotes `@angular/*` do framework ficaram em 22.3.3, porque o npm não resolve a atualização do grupo de *peer dependencies* sem `--force`. Tente de novo quando sair a próxima versão de patch.
