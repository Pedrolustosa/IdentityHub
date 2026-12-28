# Qualidade

[← Voltar ao README](../README.md)

Como rodar e manter as verificações que o CI exige: formatação, lint, cobertura, contrato da API, restore travado e Actions fixadas.

- [O que o CI verifica](#o-que-o-ci-verifica)
- [Rodar localmente](#rodar-localmente)
- [Cobertura e pisos](#cobertura-e-pisos)
- [Contrato OpenAPI](#contrato-openapi)
- [Lockfiles](#lockfiles)
- [Actions fixadas por SHA](#actions-fixadas-por-sha)
- [Testes E2E](#testes-e2e)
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
| Scripts | `node --test` nos `*.test.mjs` de `.github/scripts` e de `IdentityHubClient/e2e/support` | Um teste dos scripts do pipeline ou do apoio ao E2E falha |
| Documentação | `check-docs.mjs`, `nginx -t` e `caddy validate` (job `docs`) | Um link ou âncora local dos Markdown não existe, a CSP de um exemplo difere da documentada, ou um arquivo de `docs/examples` é inválido |
| Docker | `docker compose build` e `up --wait` (job `docker`, só no CI) | Uma imagem não constrói, a stack não fica saudável, o cadastro vem aberto, um `X-Forwarded-For` falso escapa do bloqueio ou um erro do nginx sai fora do formato |
| E2E | `npm run e2e` (job `e2e`, depois de `backend` e `frontend`) | Um cenário Playwright falha, há violação de CSP ou erro inesperado no console |

O workflow de release roda tudo isso, menos os jobs `docker` e `docs` (o release não publica imagens nem a documentação), e, sobre os dois pacotes, `check-package.mjs --api --client` (ver [Releases e implantação](deployment.md#releases-e-implantação)).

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
node --test "../.github/scripts/*.test.mjs" "e2e/support/*.test.mjs"
```

O CI usa o SDK `10.0.x`. Um SDK mais novo pode emitir avisos diferentes; na dúvida, confira com um SDK 10 antes do push (ver [Requirements](deployment.md#requirements)).

## Cobertura e pisos

- **Servidor**: coletor *Code Coverage* da Microsoft, que já vem com o `Microsoft.NET.Test.Sdk`, com saída Cobertura. O `coverage.runsettings` mede só os assemblies `IdentityHub.*` da aplicação e exclui `Migrations/` e `*.Designer.cs`.
- **Cliente**: Vitest com `@vitest/coverage-v8`. Ficam fora da medição os `*.spec.ts`, `src/main.ts`, `src/testing/**` (helpers e dados de teste) e os `*.config.ts`.
- Os pisos ficam em [`.github/coverage-floors.json`](../.github/coverage-floors.json), em porcentagem de linhas e de ramos, separados para servidor e cliente. O script soma os totais dos relatórios e falha mostrando o valor medido e o piso.
- **O piso só sobe.** Quando a cobertura medida passar o piso com folga, suba o piso no mesmo pull request. Nunca baixe um piso para fazer o CI passar: escreva os testes que faltam.
- **Pisos atuais**: servidor com 82% de linhas e 80% de ramos, cliente com 78% e 76%. Na medição de 22/12/2026, que motivou a última subida, o servidor tinha 83,92% e 84,46% e o cliente 79,36% e 77,83%: cada piso fica pelo menos 1 ponto abaixo do medido, para que uma variação pequena não derrube o CI.

## Contrato OpenAPI

O documento gerado pela API fica versionado em [`docs/openapi/identityhub.v1.json`](openapi/identityhub.v1.json), com chaves ordenadas e sem data nem versão de build. O teste `OpenApiContractTests.Snapshot_MatchesTheGeneratedDocument` compara o documento gerado com esse arquivo.

Quando uma mudança altera o contrato de propósito (rota, status, DTO, `summary`, autorização, limite), regenere o arquivo e confira o diff:

```bash
cd IdentityHubServer
UPDATE_OPENAPI_SNAPSHOT=1 dotnet test --filter FullyQualifiedName~OpenApiContractTests.Snapshot_MatchesTheGeneratedDocument
```

No PowerShell: `$env:UPDATE_OPENAPI_SNAPSHOT = "1"` antes do mesmo `dotnet test`, e `Remove-Item Env:UPDATE_OPENAPI_SNAPSHOT` depois.

Os outros testes de contrato exigem, em toda operação: `summary` e `operationId` (`Controller_Action`) únicos, resposta de sucesso com schema quando há corpo, `401` e `403` quando há autorização, `429` quando há política de limite, e erros como `ProblemDetails` com `code` e `correlationId`. Que todo erro tem mesmo `code` é garantido em três camadas, descritas em [Erros da API](erros.md#como-a-garantia-funciona): o compilador (`Result.Failure` exige o código), o código padrão por status para as respostas sem corpo e os testes de contrato (`ErrorContractTests`, `error-codes.spec.ts` e o E2E `error-contract.spec.ts`). A lista de rotas anônimas está escrita no teste: uma rota anônima nova faz o teste falhar até alguém confirmá-la ali.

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

## Testes E2E

A suíte Playwright em `IdentityHubClient/e2e` exercita o sistema inteiro:

- Chromium real;
- o build de produção servido com a CSP documentada em [deployment.md](deployment.md);
- a API compilada em Release;
- um banco SQLite novo a cada execução.

Comandos, em `IdentityHubClient`:

```bash
npx playwright install chromium          # uma vez
dotnet build ../IdentityHubServer/src/IdentityHub.Api -c Release
npm run build
npm run e2e
```

`e2e/support/start-api.mjs` sobe a API em `127.0.0.1:5099`, com `Registration:PublicEnabled = true` explícito, e grava banco, chaves e dados em `e2e/.tmp/`. Com `--registration-closed` ele sobe uma segunda instância em `127.0.0.1:5098`, com o cadastro fechado e dados em `e2e/.tmp/api-closed/`, usada só por `registration-closed.spec.ts`. Ele gera chaves e a senha do Admin semeado a cada execução e não as imprime. `e2e/support/static-server.mjs` serve `dist/` em `127.0.0.1:4300`. Os dois param ao fim da execução.

Todo teste falha se o navegador relatar uma violação de CSP. Também falha num erro de console ou de página que o próprio teste não tenha declarado como esperado, com o motivo.

### Diagnóstico da API de teste

Quando a API de teste não sobe ou termina, `start-api.mjs` escreve uma linha no `stderr`, que o Playwright mostra com o prefixo `[WebServer]`:

```text
E2E API diagnostic: phase=run result=failed exit=1 signal=none elapsed=3.9s deadline=170.0s
```

| Campo | Significado |
|---|---|
| prefixo | `E2E API` (instância aberta) ou `E2E API (registration closed)` |
| `phase` | `spawn`: o processo `dotnet` nem iniciou; `health`: iniciou, mas `/health/ready` ainda não tinha respondido; `run`: já estava saudável e terminou durante os testes; `shutdown`: encerramento pedido por `SIGINT`, `SIGTERM` ou `SIGHUP` |
| `result` | `failed` (o script sai com código diferente de zero) ou `stopped` (encerramento esperado, sai com 0 e escreve no `stdout`) |
| `exit` | Código de saída do processo da API, ou `none`. Acima de 255, a forma hexadecimal vem junto: `exit=3762504530 (0xE0434352)`, que no Windows é exceção .NET não tratada, por exemplo porta já em uso |
| `signal` | Sinal que terminou o processo, ou `none` |
| `elapsed` | Tempo desde o início do script |
| `deadline` | Prazo para `/health/ready` responder (170 s, abaixo dos 180 s do `webServer` do Playwright, para que a causa apareça antes do erro genérico) |

Como ler:

- `phase=spawn`: o .NET 10 SDK não está no `PATH`; a linha anterior traz o código do erro do sistema (`ENOENT`, por exemplo).
- `phase=health` com `exit` preenchido: a API terminou ao subir. Erros de configuração aparecem acima, só pelo nome da chave. Porta ocupada também cai aqui.
- `phase=health` com `exit=none` e `elapsed` igual a `deadline`: a API não respondeu no prazo e o script a encerrou.
- `phase=run`: a API caiu no meio da suíte. Os testes seguintes falham; a causa é esta linha.

A linha não traz variáveis de ambiente, argumentos, caminhos, chaves, tokens nem a saída da API, e o formatador (`e2e/support/api-diagnostic.mjs`, testado com `node --test`) descarta valores que não sejam um código de saída ou um nome de sinal. A saída da própria API continua aparecendo como antes, com nível `Warning`.

Fora do Windows, o `playwright.config.ts` pede o encerramento das duas APIs com `SIGTERM` (`gracefulShutdown`), e o script responde com a linha `phase=shutdown result=stopped`. No Windows o Playwright não faz encerramento gracioso: ele mata o processo com `taskkill /F`, e essa linha não aparece. Numa execução normal não aparece nenhuma linha `failed`.

### Cenários

| Arquivo | O que protege | Achado |
|---|---|---|
| `boot-config.spec.ts` | `config.json` lido em tempo de execução, sem cache, e usado como URL da API; mensagem estática quando ele falha | CFG-01 |
| `auth-login-logout.spec.ts` | Login, mensagem genérica de senha errada, logout, rota protegida e idioma persistido | — |
| `register-profile-password.spec.ts` | Registro, perfil sem campo de senha, troca de senha só por `change-password`: a senha antiga deixa de valer e a outra sessão é encerrada | SEC-03 |
| `session-refresh-resilience.spec.ts` | Renovação bem-sucedida troca o cookie; falha de rede, 429 e 503 mantêm a sessão e o cookie; reuso do refresh token encerra a sessão como comprometida | FE-01, SEC-05 |
| `session-multitab-lock.spec.ts` | Duas abas com 401 simultâneo fazem uma só renovação, continuam com o mesmo cookie e não disparam detecção de reuso | FE-01, SEC-05 |
| `token-storage.spec.ts` | Nenhum JWT em `localStorage`, `sessionStorage`, IndexedDB, `document.cookie`, `window.name` ou na URL; só a marca `identityhub.session` e o idioma ficam salvos; o login não devolve `refreshToken`; o cookie é `HttpOnly`, `SameSite=Strict`, `Path=/api/auth`, sem `Domain` e com validade longa | — |
| `session-restore.spec.ts` | F5 e uma segunda aba restauram a sessão pelo cookie; sem cookie, vai para o login sem mensagem de erro e com `returnUrl`; com 503, mostra a tela de sessão indisponível, mantém o cookie e o botão de tentar de novo restaura | — |
| `cookie-reuse-detection.spec.ts` | Reapresentar um cookie já trocado, depois da tolerância, responde `refresh_token_reused`, encerra a sessão no navegador, apaga o cookie e grava um `RefreshTokenReuseDetected` | SEC-05 |
| `csrf.spec.ts` | `refresh-token` e `logout` sem o cabeçalho do cliente, com valor errado, de origem desconhecida ou com `Sec-Fetch-Site: cross-site` recebem `403 csrf_rejected` sem trocar o cookie; uma página de outro site não consegue chamar a renovação | — |
| `logout-multitab.spec.ts` | Sair numa aba tira a outra, apaga o cookie e a marca de sessão; sair com a API fora do ar também encerra a sessão local | — |
| `admin-users-sessions.spec.ts` | Desativação pelo Admin encerra a sessão ativa do usuário, bloqueia o login e é auditada | SEC-03 |
| `privilege-escalation.spec.ts` | Gestor limitado não concede permissão que não tem, não atribui perfil mais forte nem altera um Admin; não altera o perfil público `User` (aviso na tela e `public_role_restricted`); não desativa usuário com mais permissões; aprovador com a permissão só temporária não aprova; os bloqueios são auditados | SEC-01, SEC-11, SEC-12, SEC-13 |
| `admin-creates-user.spec.ts` | Na instância com cadastro fechado, o Admin cria uma conta pela tela; o e-mail repetido mostra `user_already_exists`; o usuário entra com a senha temporária, cai em `change-password` com o aviso de troca obrigatória e, depois de trocar, entra normalmente; a auditoria não traz a senha temporária nem o e-mail completo, e o cadastro público continua `403` | INF-04 |
| `admin-create-privilege.spec.ts` | Gestor com `users.manage` vê o perfil Admin e o perfil mais forte desabilitados na criação; pela API recebe `403 admin_role_restricted` e `403 privilege_escalation`, e nenhuma conta é criada | INF-04, SEC-01 |
| `admin-reset-two-factor.spec.ts` | O Admin redefine o 2FA de um usuário pela tela: a sessão aberta do usuário é encerrada, a chave de API dele responde `401`, o login seguinte não pede código e a auditoria traz as contagens sem a senha do Admin; cinco senhas do Admin erradas não mudam nada e a sexta mostra o bloqueio com o campo desabilitado | INF-04 |
| `api-key-revocation.spec.ts` | Troca de senha (com aviso na tela) e desativação revogam as chaves de API do usuário (401), sem afetar as de outro usuário; o evento `ApiKeysRevoked` traz motivo e quantidade | SEC-14 |
| `two-factor.spec.ts` | Ativação do 2FA pela chave manual, códigos de recuperação exibidos uma vez, login exige o código e rejeita o errado | — |
| `login-throttle.spec.ts` | Cinco senhas erradas para o Admin, vindas de uma conexão, bloqueiam só essa conexão: o aviso mostra os minutos, os campos ficam desabilitados e a API responde `429 login_temporarily_blocked` com `Retry-After`; o Admin entra normalmente por outro prefixo. A conexão é simulada com `X-Forwarded-For`, aceito do loopback em Development, com um prefixo IPv6 aleatório por execução | INF-02 |
| `login-unknown-identifier-audit.spec.ts` | Logins falhos com e-mail inexistente (pela tela e pela API), com texto sem `@` e com texto que não é e-mail, vindos de um prefixo IPv6 aleatório: a auditoria (API e tela) mostra só o identificador mascarado (`t***@dominio`), o texto digitado nunca aparece, a partir do teto (`UnknownAccountAuditLimit = 5`) os eventos extras não aparecem e há exatamente um `LoginBlocked` com `security.login_flood_detected` para a conexão. Com o mascaramento desligado, o teste falha | SEC-17 |
| `registration-closed.spec.ts` | Na instância fechada, o login esconde o link de cadastro, `/register` volta ao login com a mensagem e `register` responde o mesmo `403 registration_closed` para e-mail novo e existente; na instância aberta, o link e a tela continuam | SEC-08 |
| `api-security-headers.spec.ts` | Cabeçalhos de segurança da API; nenhuma resposta (200, 401 e 404) traz `Server`, `X-Powered-By`, `X-AspNet-Version` ou `X-AspNetMvc-Version`; `ProblemDetails` com `code` e `correlationId` | SEC-16 |
| `error-contract.spec.ts` | `401` sem token, com token inválido e com chave de API inválida trazem o mesmo `ProblemDetails` com `authentication_required` e `correlationId`, com `WWW-Authenticate` do esquema usado (`Bearer` ou `ApiKey`); rota inexistente responde `404 not_found`; cadastro repetido responde `409 registration_conflict`. Sem `UseStatusCodePages`, o teste falha | QLD-04 |
| `jit-access.spec.ts` | Acesso temporário aprovado passa a valer (após novo login); negado não concede nada | SEC-01 |
| `support-contracts.spec.ts` | Vetores RFC 4226/6238 do helper TOTP e a CSP de `deployment.md` igual à servida nos testes | — |

### Depurar

- `npx playwright test --config e2e/playwright.config.ts --ui` abre o modo interativo.
- `npm run e2e -- --trace on` grava o trace de todos os testes. `npx playwright show-trace <arquivo>` abre um trace.
- O relatório HTML fica em `e2e/playwright-report` (`npx playwright show-report e2e/playwright-report`).
- Para rodar um arquivo: `npm run e2e -- two-factor`.

Traces e relatórios podem conter o cabeçalho `Authorization`, o cookie de renovação e tokens de teste. O CI só os publica quando o job falha, com retenção de 7 dias. Os tokens valem apenas para o banco descartável daquela execução.

### Regras

- **Defeito encontrado**: o teste fica com `test.fixme` e um motivo curto que descreve o defeito. A correção vai num PR próprio, que remove o `fixme`.
- **Sem mais tentativas**: no CI, `retries` é 1 e localmente 0. Não aumente para esconder instabilidade, nem use `continue-on-error`. Um teste instável é corrigido ou marcado `fixme` com motivo.
- **Sem espera fixa**: nada de `waitForTimeout`. Espere por um elemento, uma URL ou uma requisição. A única exceção é `cookie-reuse-detection.spec.ts`, que espera os 10 segundos de `Auth:RefreshTokenReuseGraceSeconds` passarem: não há evento a observar, e reduzir a tolerância no E2E mudaria o comportamento das outras abas.
- **Valores de cookie**: os testes comparam só uma impressão SHA-256 truncada do cookie de renovação (`refreshCookieFingerprint`), nunca o valor, para que ele não apareça em mensagens de falha nem no relatório.
- **Textos da interface**: os testes usam `t()`, que lê `public/i18n/pt.json`. Não repita textos no teste.
- **Seletores**: papel e rótulo acessíveis. `data-testid` só onde não há papel nem rótulo: a chave manual do 2FA (`two-factor-shared-key`), os avisos de chaves de API (`change-password-api-keys-notice`, `revoke-all-api-keys-warning`), o aviso do perfil público (`public-role-notice`), a tela de sessão indisponível (`session-unavailable`), o aviso de bloqueio do login e do 2FA (`login-blocked`) e o parágrafo do link de cadastro (`register-link`).

### Lacunas conhecidas

- Recuperação de senha por e-mail.
- Fluxo OIDC completo (autorização, consentimento e troca de código).
- Acessibilidade automatizada.
- Outros navegadores além do Chromium.
- Carga e desempenho.

## Dívidas conhecidas

- **Busca por texto sem índice**: as buscas de usuários, solicitações de acesso e auditoria usam `lower(coluna) LIKE '%termo%'` (o `Contains` do EF sem diferenciar maiúsculas). Um índice B-tree não ajuda nesse padrão, então a busca lê a tabela inteira dentro dos outros filtros. FTS5 ficou de fora para manter a semântica de "contém" sem diferenciar maiúsculas. O que limita o custo: o termo tem tamanho máximo (100 caracteres em usuários e solicitações, 256 na auditoria, com o 400 de validação de sempre), a busca na auditoria sem `from` cobre só os últimos `Audit:SearchDefaultWindowDays` dias e usa o índice de `OccurredAt`, e a paginação usa índices na ordenação (`IX_AspNetUsers_FullName`, `IX_AccessRequests_CreatedAt`, `IX_AccessRequests_Status_CreatedAt`, `IX_AuditLogs_OccurredAt`). Toda listagem paginada tem desempate pelo `Id` (pela `Sequence` na auditoria), então registros com o mesmo valor de ordenação não se repetem nem somem entre páginas.

- **Regras de lint**: todas as regras ativas (`recommended` do TypeScript, `tsRecommended`, `templateRecommended`, `templateAccessibility`, `prefer-on-push-component-change-detection` e `prefer-standalone`) estão sem violações. Nenhuma regra foi desligada, não há `eslint-disable` e o build do servidor não tem `NoWarn`.
- **`FrameworkReference` no Application**: o projeto `IdentityHub.Application` referencia `Microsoft.AspNetCore.App` inteiro. Não há nenhum `using Microsoft.AspNetCore.*` nele; o que a referência entrega são dez `using` de `Microsoft.Extensions.*` (`Logging` em 7 arquivos, `DependencyInjection`, `Options` e `Caching.Memory` em 1 cada). Tirar a referência exigiria quatro pacotes NuGet novos (`Microsoft.Extensions.DependencyInjection.Abstractions`, `Logging.Abstractions`, `Options` e `Caching.Abstractions`), e a regra do projeto é não acrescentar pacote por arrumação. A referência fica até haver outro motivo para mexer nas dependências do Application.
- **xUnit 2 legado**: os testes do servidor usam `xunit` 2.9.3, a última versão da linha 2, que o projeto xUnit trata como legado. A migração para `xunit.v3` é uma troca de major com pacote novo e fica fora das atualizações de minor e patch. Ela exige: trocar `xunit` por `xunit.v3` em `Directory.Packages.props` e no `.csproj`; transformar o projeto de testes num executável (`OutputType` `Exe`); confirmar que `xunit.runner.visualstudio` 4.x e `Microsoft.NET.Test.Sdk` rodam o v3 (o SDK 18 é outra major, também adiada); adaptar o único `IAsyncLifetime` (passa a usar `ValueTask`) e a única fixture de classe; regenerar os lockfiles; e conferir que o coletor *Code Coverage* e o `coverage.runsettings` continuam medindo o mesmo, antes de comparar com os pisos.
- **Majors adiadas**: `Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*` (10.0.16 → 11.0.1, junto com a troca de .NET 10 para 11), `Microsoft.NET.Test.Sdk` (17.14.2 → 18.13.0) e `typescript` (6.0.3 → 7.1.2, que o Angular 22 não aceita) ficam na major atual. Não há vulnerabilidade conhecida nelas (`dotnet list package --vulnerable --include-transitive` e `npm audit` limpos em 22/12/2026).
- **Dependências indiretas atrás**: algumas dependências indiretas têm patch ou minor mais novo (`Polly.*` 8.4.2, `Microsoft.CodeAnalysis.*` 5.0.0, alguns `Microsoft.Extensions.*` em 10.0.15, `Microsoft.IdentityModel.Protocols.OpenIdConnect` 8.19.2, que vem do `JwtBearer`, entre outras). Elas seguem a versão que o pacote direto pede; fixar cada uma exigiria uma entrada nova em `Directory.Packages.props` sem motivo de segurança, então ficam como estão.

### Estado após a terceira auditoria

Resolvido nesta rodada: revogação de sessões e chaves de API na troca e na redefinição de senha, na desativação e na revogação total; escalada de privilégio bloqueada pela posse permanente; perfis públicos restritos ao Admin; ferramentas do assistente condicionadas a permissão; bloqueio de login por identificador e conexão; chave TOTP cifrada; cadastro público fechado por padrão fora de Development; refresh token só em cookie `HttpOnly` e access token só em memória; exceções engolidas agora registradas; `IIdentityService` dividida; cabeçalho `Server` removido; diagnóstico da API do E2E; pisos de cobertura mais altos.

Riscos que ficam, e por quê:

- **XSS ainda age dentro da aba**: o cookie `HttpOnly` impede que um script injetado leia o refresh token, mas não impede que ele use o access token da memória, ou peça uma renovação pelo próprio cliente, enquanto a aba estiver aberta. A proteção contra isso continua sendo a CSP e o cliente não usar `innerHTML` nem `bypassSecurityTrust*`.
- **Códigos de recuperação do 2FA sem hash**: o ASP.NET Core Identity os guarda assim. Proteja o arquivo do banco e os backups.
- **Logs com o objeto da exceção**: `ApiKeyAuthenticationHandler` (último uso da chave) e `AccessExpirationService` ainda passam a exceção ao logger. Resolvido depois, na quarta auditoria (BE-07).
- **Lacunas do E2E**: as listadas em [Lacunas conhecidas](#lacunas-conhecidas).

### Estado após a quarta auditoria

- **BE-07 (resolvido):** nenhuma chamada de log em `src/` recebe o objeto da exceção; os pontos restantes (`ApiKeyAuthenticationHandler` e os dois de `AccessExpirationService`) registram mensagem estável e tipo da exceção. Os `catch` que ignoravam a falha do `chmod` do anel de chaves e a chave de bloqueio ilegível agora avisam (`KEYRING_PERMISSIONS_NOT_APPLIED`, `LOGIN_THROTTLE_KEY_REGENERATED`). O teste `LogHygieneTests` lê os `.cs` de `src/` e falha se uma chamada de log receber a exceção; a lista de exceções dele está vazia. Ver [Alertas](operacao.md#alertas).
- **ARQ-03 (resolvido):** `ApiKey` tem estado protegido como `AccessRequest` e `RefreshToken`: setters privados, criação por `ApiKey.Create` (as mesmas regras do handler), `Revoke` devolvendo `bool` e escopo imutável. A regra de "chave ativa" existe num só lugar (`ApiKey.ActiveAt`), usada pela entidade, pelas revogações em lote e pela contagem do painel.
- **SEC-17 (resolvido):** login falho com conta inexistente grava o identificador mascarado, e só as primeiras `UnknownAccountAuditLimit` falhas por conexão e janela viram evento. O mesmo mascaramento vale para `forgot-password` e `reset-password` com e-mail inexistente. Ver [What a failed sign-in records](authentication.md#what-a-failed-sign-in-records).
- **QLD-04 (resolvido):** toda resposta de erro traz `code` e `correlationId`. `Result.Failure` exige o código, os 63 pontos que não tinham código ganharam um do catálogo `ErrorCodes`, e as respostas sem corpo (`401`, `403`, `404`, `405`, `413`, `415`, `500`) viram `ProblemDetails` com o código do status. O `401` tem o mesmo corpo para qualquer causa (`authentication_required`). Ver [Erros da API](erros.md).
- **INF-04 (resolvido):** o Admin cria contas com o cadastro público fechado (`POST /api/users`), com senha temporária validada pela política e troca obrigatória no primeiro login, e redefine o 2FA de outro usuário (`DELETE /api/users/{id}/two-factor`) confirmando a própria senha. A redefinição remove a chave e os códigos de recuperação, encerra as sessões, revoga as chaves de API e invalida os access tokens, numa transação auditada. As duas ações usam `users.manage` e as mesmas regras de privilégio. Ver [Creating accounts with registration closed](administration.md#creating-accounts-with-registration-closed) e [Resetting another user's 2FA](administration.md#resetting-another-users-2fa).
- **OPS-05 (resolvido):** `LoginThrottles` tem teto (`MaxEntries`), limpeza oportunista em lote e remoção das linhas antigas sem bloqueio vigente. Ver [Tabela de bloqueio de login](operacao.md#tabela-de-bloqueio-de-login).

O que continua:

- **Eventos antigos com o identificador cru**: a cadeia HMAC não permite reescrevê-los.
- **Atacante com muitos prefixos**: cada conexão nova ganha o próprio teto de auditoria e consome linhas de bloqueio (duas por conexão no pior caso) até `MaxEntries`; o que o segura é o limite de requisições por conexão.
- **Uma diferença de tempo depois do teto**: passada a cota de uma conexão, um login com conta inexistente deixa de gravar um evento de auditoria que um login com conta existente ainda grava. Os dois caminhos fazem a mesma consulta ao contador, mas não a mesma escrita na auditoria. A diferença é de uma inserção no SQLite, pequena perto do hash da senha, e só aparece para quem já passou do teto naquela conexão.
- **Erros fora do contrato `ProblemDetails`**: os endpoints do protocolo OIDC (`/connect/*`) respondem no formato OAuth 2.0 do OpenIddict, e `/health/*` no formato do health check. Os dois seguem as próprias especificações e ficam fora de [Erros da API](erros.md).
- **`500` sem teste por HTTP**: o código `internal_error` é verificado na tabela de status, mas nenhum teste provoca uma exceção real numa rota.
- **Entidades com setters públicos**: `AuditLog` (16 propriedades) e `LoginThrottle` (7) no Domain, e os tipos do ASP.NET Core Identity em Infrastructure (`ApplicationUser`, `ApplicationRole`, `RolePermission`). `AuditLog` é gravado uma vez pela cadeia de integridade e `LoginThrottle` só pelo serviço de bloqueio, mas nenhum dos dois protege o próprio estado.
- **Log fora do formato estável no cliente de IA**: `AnthropicAiClient` já registra só o tipo da exceção, mas com texto livre (`AI provider request failed`), não com uma mensagem estável em caixa alta. O assistente ficou fora desta rodada.
- **Senha temporária entregue fora do sistema**: o Admin cria a senha e a repassa ao usuário por outro canal; o sistema não envia convite.
- **Último Admin sem autenticador**: sem outro Admin para redefinir o 2FA, a recuperação é o procedimento manual no banco de [When an Admin loses the authenticator](administration.md#when-an-admin-loses-the-authenticator).
- **`forgot-password` sem teto por conexão**: o identificador é mascarado, mas cada pedido com e-mail inexistente ainda grava um evento; o limite é o de requisições por conexão.
