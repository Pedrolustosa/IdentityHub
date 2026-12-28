# IdentityHub

**Plataforma de gerenciamento de identidade e acesso (IAM) auto-hospedada**: login com 2FA, permissões granulares, acesso temporário com aprovação, chaves de API, trilha de auditoria verificável e provedor OpenID Connect, com interface em português e inglês.

[Read in English](README.en.md)

[![CI](https://img.shields.io/github/actions/workflow/status/Pedrolustosa/IdentityHub/ci.yml?branch=master&style=for-the-badge&logo=githubactions&logoColor=white&label=CI)](https://github.com/Pedrolustosa/IdentityHub/actions/workflows/ci.yml) [![License: MIT](https://img.shields.io/badge/License-MIT-green?style=for-the-badge)](LICENSE)

![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=csharp&logoColor=white) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![Entity Framework Core](https://img.shields.io/badge/EF_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![SQLite](https://img.shields.io/badge/SQLite-003B57?style=for-the-badge&logo=sqlite&logoColor=white) ![OpenIddict](https://img.shields.io/badge/OpenIddict-F7931E?style=for-the-badge&logo=openid&logoColor=white) ![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white) ![Swagger](https://img.shields.io/badge/Swagger-85EA2D?style=for-the-badge&logo=swagger&logoColor=black) ![xUnit](https://img.shields.io/badge/xUnit-5E1F87?style=for-the-badge&logo=dotnet&logoColor=white) ![OpenTelemetry](https://img.shields.io/badge/OpenTelemetry-000000?style=for-the-badge&logo=opentelemetry&logoColor=white)

![Angular](https://img.shields.io/badge/Angular_22-DD0031?style=for-the-badge&logo=angular&logoColor=white) ![TypeScript](https://img.shields.io/badge/TypeScript-3178C6?style=for-the-badge&logo=typescript&logoColor=white) ![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-06B6D4?style=for-the-badge&logo=tailwindcss&logoColor=white) ![PWA](https://img.shields.io/badge/PWA-5A0FC8?style=for-the-badge&logo=pwa&logoColor=white) ![Vitest](https://img.shields.io/badge/Vitest-6E9F18?style=for-the-badge&logo=vitest&logoColor=white) ![Playwright](https://img.shields.io/badge/Playwright-2EAD33?style=for-the-badge&logo=playwright&logoColor=white) ![GitHub Actions](https://img.shields.io/badge/GitHub_Actions-2088FF?style=for-the-badge&logo=githubactions&logoColor=white)

## Capturas de tela

| Painel do Admin | Usuários |
|---|---|
| ![Painel do Admin com métricas de usuários, 2FA, sessões e acessos](docs/imagens/painel-admin.png) | ![Lista de usuários com perfis, 2FA e ações](docs/imagens/usuarios.png) |

| Perfis e permissões | Simulador de acesso |
|---|---|
| ![Perfis e o catálogo de permissões](docs/imagens/perfis-permissoes.png) | ![Simulador mostrando as permissões efetivas e a origem de cada uma](docs/imagens/simulador-acesso.png) |

| Aprovação de acesso temporário | Auditoria |
|---|---|
| ![Solicitações de acesso temporário pendentes](docs/imagens/acesso-temporario.png) | ![Trilha de auditoria com integridade verificada](docs/imagens/auditoria.png) |

<details>
<summary><strong>Tela de login</strong></summary>

![Tela de login](docs/imagens/login.png)

</details>

Todas as capturas usam dados fictícios.

## Diferenciais

- **Provedor OpenID Connect.** Outros aplicativos oferecem "Entrar com IdentityHub" sem guardar senhas, pelo fluxo Authorization Code com PKCE obrigatório. [Detalhes](docs/openid-connect.md)
- **Acesso temporário com aprovação.** Em vez de ganhar uma permissão "para sempre, por garantia", a pessoa pede um perfil por algumas horas, outra pessoa aprova e o acesso acaba sozinho. [Detalhes](docs/access-control.md#temporary-access-just-in-time)
- **Simulador de acesso.** Responde por que alguém tem uma permissão, quem tem uma permissão e o que uma mudança faria, antes de fazer a mudança. [Detalhes](docs/access-control.md#access-simulator)
- **Permissões granulares sem escalada de privilégio.** Os perfis são montados com permissões `recurso.acao`. Quem não é Admin só concede, atribui ou altera o que já tem de forma permanente, e o perfil Admin só é atribuído por um Admin. [Detalhes](docs/access-control.md#roles-and-permissions)
- **Sessões que caem na hora.** O access token fica só na memória da aba. O refresh token é rotativo e fica num cookie `HttpOnly`; reapresentar um token já trocado, fora de uma janela curta de tolerância, encerra a sessão. Trocar a senha, desativar a conta ou zerar o 2FA encerra todas as sessões e chaves de API do usuário. [Detalhes](docs/authentication.md#session-revocation)
- **Dois fatores com recuperação administrativa.** O 2FA é TOTP, com códigos de recuperação de uso único, e a chave do autenticador fica cifrada no banco. Um Admin pode redefinir o 2FA de outra pessoa confirmando a própria senha, e a ação fica auditada. [Detalhes](docs/authentication.md#two-factor-authentication)
- **Contas criadas pelo Admin com o cadastro fechado.** O cadastro público é fechado por padrão fora de Development. O Admin cria a conta com uma senha temporária, que a pessoa troca no primeiro login. [Detalhes](docs/administration.md#creating-accounts-with-registration-closed)
- **Auditoria que revela adulteração.** Uma operação crítica só se conclui se o evento for gravado na mesma transação, e cada evento é encadeado ao anterior por HMAC. [Detalhes](docs/administration.md#integrity)
- **Bloqueio contra força bruta sem trancar o dono.** As tentativas são contadas por identificador e por origem (prefixo `/64` no IPv6), então um atacante não consegue bloquear a conta de quem entra de outro lugar. [Detalhes](docs/authentication.md#sign-in-blocking)

Há também chaves de API com escopo de leitura ou acesso total, um assistente de IA opcional que só lê dados e cujas ferramentas exigem permissão, e um app instalável (PWA) em português e inglês.

## Arquitetura

```mermaid
flowchart LR
    Browser["Cliente Angular"] -->|"access token (memória)"| Api
    Browser -->|"cookie HttpOnly: renovação"| Api
    Scripts["Scripts"] -->|"chave de API"| Api
    Apps["Outros apps"] -->|"OpenID Connect + PKCE"| Api

    subgraph Server["IdentityHubServer"]
        Api["IdentityHub.Api"] --> Application["IdentityHub.Application"]
        Api --> Infrastructure["IdentityHub.Infrastructure"]
        Infrastructure --> Application
        Application --> Domain["IdentityHub.Domain"]
    end

    Infrastructure --> Db[("SQLite")]
    Infrastructure --> Smtp["Servidor SMTP"]
    Infrastructure -.->|opcional| Ai["Provedor de IA"]
```

- **Clean Architecture:** as dependências apontam para dentro, e `Infrastructure` implementa as interfaces declaradas em `Application`.
- **CQRS próprio:** cada caso de uso é um comando ou uma consulta com o seu handler (`ICommandHandler` / `IQueryHandler`), agrupados por funcionalidade, sem biblioteca de mediação.
- **Erros como valor:** os handlers devolvem `Result` com um `ErrorKind`, e a API traduz isso em `ProblemDetails` com o status e um `code` estável, que o cliente usa para mostrar a mensagem no idioma certo ([catálogo de erros](docs/erros.md)).
- **Cliente por funcionalidade:** componentes standalone com signals, uma pasta por funcionalidade em `src/app/features` e serviços e guardas em `src/app/core`.

## Segurança em resumo

- **Nenhum segredo no repositório:** a API não sobe com valor ausente, fraco ou já publicado, e diz qual chave está errada sem mostrar o valor.
- **Credenciais guardadas como hash:** senhas (ASP.NET Core Identity), chaves de API e refresh tokens (SHA-256) e segredos de clientes OIDC (OpenIddict).
- **Revogação imediata:** o access token é conferido a cada requisição, então trocar a senha, desativar a conta ou zerar o 2FA vale na hora.
- **Sem descoberta de contas:** o login responde igual para e-mail inexistente e senha errada, e os e-mails inexistentes aparecem mascarados na auditoria.
- **Erros previsíveis:** toda resposta de erro traz `code` e `correlationId`, e nenhuma traz mensagem de exceção.
- **Produção estrita:** fora de Development, a API recusa CORS curinga, URLs locais, limite de requisições desligado e SMTP sem TLS.

Os riscos que as auditorias deixaram registrados são estes:
- um script injetado (XSS) ainda pode usar a sessão enquanto a aba estiver aberta;
- os códigos de recuperação do 2FA ficam no banco sem hash, como o ASP.NET Core Identity os guarda;
- um atacante com muitos prefixos IPv6 só é contido pelo limite de requisições por conexão;
- não há exclusão nem exportação de conta, só desativação, e a auditoria guarda e-mail, IP e agente do navegador sem prazo. Um pedido de eliminação ou de exportação de dados exige intervenção manual no banco: defina como anonimizar uma conta antes de abrir o cadastro ao público ([Retenção e limites](docs/administration.md#retention-and-limitations), em inglês).

Detalhes em [Autenticação](docs/authentication.md) e [Controle de acesso](docs/access-control.md).

## Como rodar

### Docker

Para testar o projeto na sua máquina só com Docker: defina `IDENTITYHUB_JWT_KEY`, `IDENTITYHUB_ADMIN_EMAIL` e `IDENTITYHUB_ADMIN_PASSWORD`, rode `docker compose up --build` e abra `http://localhost:8080`. É só para uso local, e o OpenID Connect não funciona por HTTP. [Variáveis, dados e limites](docs/deployment.md#docker) (em inglês).

### Sem Docker

**Pré-requisitos:** [.NET SDK 10](https://dotnet.microsoft.com/download) e [Node.js](https://nodejs.org/) 22.22.3+, 24.15+ ou 26+ (a faixa aceita pelo Angular 22), com npm. O banco é SQLite e é criado na primeira execução.

### IdentityHubServer

```bash
cd IdentityHubServer
dotnet restore
dotnet user-secrets set "Jwt:Key" "<chave gerada>" --project src/IdentityHub.Api
dotnet user-secrets set "SeedAdmin:Email" "<seu e-mail>" --project src/IdentityHub.Api
dotnet user-secrets set "SeedAdmin:Password" "<senha forte>" --project src/IdentityHub.Api
dotnet dev-certs https --trust
dotnet run --project src/IdentityHub.Api --launch-profile https
```

- **Chave JWT:** gere com `openssl rand -base64 48`, no Git Bash; o [comando em PowerShell](docs/configuration.md#generating-the-jwt-key) também serve.
- **Endereços:** a API responde em `https://localhost:5001` (e `http://localhost:5000`, que redireciona), e a referência da API fica em `https://localhost:5001/swagger`, só em Development.
- **Se a API não subir:** ela lista no console todas as configurações que faltam ou estão inseguras.

### IdentityHubClient

```bash
cd IdentityHubClient
npm ci
npm start
```

O cliente abre em `http://localhost:4200` e chama a API em `https://localhost:5001` (definido em `src/config/development/config.json`).

### Primeiro acesso

Na primeira execução, a API cria os perfis de sistema e o Admin com o `SeedAdmin:Email` e o `SeedAdmin:Password` que você definiu nos user-secrets. Não existe senha padrão. A senha precisa ter 8 caracteres ou mais, com letra maiúscula, letra minúscula e dígito. No primeiro login o sistema exige trocar a senha antes de qualquer outra ação, e isso não pode ser desligado fora de Development. [Detalhes](docs/configuration.md#admin-first-access)

### Testes

```bash
# IdentityHubServer
dotnet test

# IdentityHubClient
npm test -- --watch=false
npm run lint

# E2E (IdentityHubClient): sobe a API em Release e o build de produção, com banco descartável
npx playwright install chromium
dotnet build ../IdentityHubServer/src/IdentityHub.Api -c Release
npm run build
npm run e2e
```

## Configuração principal

| Chave | Development | Fora de Development | Efeito |
|---|---|---|---|
| `Registration:PublicEnabled` | `true` quando não definida | `false` quando não definida | Abre ou fecha o cadastro público. Fechado, `register` responde `403 registration_closed` e as contas são criadas pelo Admin |
| `Registration:RequireEmailConfirmation` | `false` | `false` | Exige confirmar o e-mail antes do primeiro login. Recomendado quando o cadastro está aberto |
| `Ai:Provider` | `Disabled` | `Disabled` | Liga o assistente (`Anthropic`, com `Ai:ApiKey`). Desligado, a rota responde `503 ai_disabled` |
| `Auth:LoginThrottle:MaxEntries` | `20000` | `20000` | Teto de linhas da tabela de bloqueio de login. Uma linha com bloqueio vigente nunca é removida |
| `ForwardedHeaders:KnownProxies` | vazio (aceita o loopback) | vazio: cabeçalhos ignorados, com aviso na subida | Proxies cujo `X-Forwarded-For` é aceito. Sem isso, todos os usuários dividem o limite do IP do proxy |
| `Email:Provider` | `Log` | `Smtp`, obrigatório com `Host`, `Port` e `FromAddress` | Envio de redefinição de senha, confirmação e aviso de 2FA redefinido |
| `SeedAdmin:RequirePasswordChange` | `true` | `true`, e não pode ser `false` | Obriga o primeiro Admin a trocar a senha |

Todas as chaves e regras estão em [Configuração](docs/configuration.md) e [Implantação](docs/deployment.md).

## Colocando em produção

- **Uma única instância:** a ordem da trilha de auditoria e a revogação imediata de sessões dependem do estado do processo. [Implantação](docs/deployment.md#data-protection-keys)
- **Proxy reverso confiável:** liste-o em `ForwardedHeaders:KnownProxies` e faça-o enviar `X-Forwarded-For`, porque o bloqueio de login e os limites dependem do IP real. [Proxies confiáveis](docs/deployment.md#trusted-proxies)
- **Backup do banco junto com o anel de chaves do Data Protection:** as chaves TOTP são cifradas com ele, e restaurar um sem o outro faz os códigos dos autenticadores falharem. [O que salvar](docs/operacao.md#o-que-salvar)
- **Cadastro público:** fica fechado por padrão fora de Development; se for aberto, ligue a confirmação de e-mail. [Cadastro público](docs/authentication.md#public-registration)
- **Pelo menos dois Admins com autenticador próprio:** o último Admin que perder o autenticador só volta pelo procedimento manual no banco. [Recuperação do Admin](docs/administration.md#when-an-admin-loses-the-authenticator)
- **SMTP com TLS:** fora de Development é obrigatório e leva a redefinição de senha e o aviso de 2FA redefinido. [Segurança do SMTP](docs/deployment.md#smtp-security)
- **Assistente de IA desligado (`Ai:Provider = Disabled`, o padrão)** até o provedor real ser testado no seu ambiente. [Assistente](docs/administration.md#ai-assistant)

O roteiro de implantação, rollback, rotação de chaves e incidentes está em [Operação](docs/operacao.md). O workflow de release, disparado por uma tag `vX.Y.Z`, roda o CI, gera os pacotes da API e do cliente com `SHA256SUMS` e atestado de proveniência, e abre um rascunho de release para revisão ([Releases e implantação](docs/deployment.md#releases-e-implantação)).

## Qualidade e engenharia

Todo pull request para `master` passa pelo CI:
- servidor:
  - restore travado por `packages.lock.json`;
  - `dotnet format`;
  - build Release com avisos tratados como erro;
  - testes com cobertura e piso;
  - verificação de pacotes vulneráveis;
- cliente:
  - ESLint e Prettier;
  - testes Vitest com cobertura e piso;
  - build de produção e conferência do conteúdo do pacote;
  - `npm audit`;
- E2E com Playwright no Chromium, contra a API real em Release.

O workflow de segurança roda CodeQL, revisão de dependências e varredura de segredos (gitleaks). Toda GitHub Action é fixada por SHA. O contrato da API fica versionado em [`docs/openapi/identityhub.v1.json`](docs/openapi/identityhub.v1.json): um teste falha se o contrato mudar sem esse arquivo ser atualizado.

Medido em 22/12/2026 nesta versão:
- servidor: 1496 testes, com cobertura de 84,97% das linhas e 86,10% dos ramos (pisos de 82% e 80%);
- cliente: 708 testes, com 80,28% das linhas e 78,63% dos ramos (pisos de 78% e 76%);
- E2E: 62 cenários.

O projeto passou por quatro rodadas de auditoria técnica e uma verificação final, com sondas contra uma instância local e mutações propositais para provar que os testes pegam a regressão. A última rodada fechou sem nenhum achado crítico, alto, médio ou baixo aberto, só três observações informativas. Isso quer dizer que não há defeito conhecido dessas gravidades, não que não exista risco (ver [Segurança em resumo](#segurança-em-resumo)). Como rodar cada verificação está em [Qualidade](docs/qualidade.md).

## Documentação

| Guia | Conteúdo |
|---|---|
| [Configuração](docs/configuration.md) | Configurações, segredos, primeiro Admin, limites de requisição |
| [Implantação](docs/deployment.md) | HTTPS, regras de produção, proxy reverso, cookie, Data Protection, releases |
| [Operação](docs/operacao.md) | Deploy, rollback, rotação de chaves, incidentes, monitoramento, backup e restore |
| [Autenticação](docs/authentication.md) | Login, bloqueio, redefinição de senha, 2FA, sessões, armazenamento de tokens, chaves de API |
| [Controle de acesso](docs/access-control.md) | Usuários, perfis, permissões, regras contra escalada, simulador, acesso temporário |
| [Administração](docs/administration.md) | Auditoria, criação de contas, redefinição de 2FA, painel, assistente de IA |
| [OpenID Connect](docs/openid-connect.md) | Registro de aplicativos, endpoints, escopos, teste com curl |
| [Aplicativo cliente](docs/client-app.md) | Foto de perfil, PWA, notificações, tema, idiomas |
| [Desenvolvimento](docs/development.md) | Testes, CI, dependências, configurações do GitHub |
| [Erros da API](docs/erros.md) | Formato do erro e cada `code`, com status e texto da tela |
| [Qualidade](docs/qualidade.md) | Lint, formatação, pisos de cobertura, contrato OpenAPI, E2E |
| [Contrato OpenAPI](docs/openapi/identityhub.v1.json) | Documento OpenAPI versionado da API |

Os guias de operação, qualidade e erros estão em português; os demais estão em inglês.

## Estrutura do repositório

```text
IdentityHub/
├── IdentityHubServer/            API ASP.NET Core (.NET 10)
│   ├── src/                      Api, Application, Domain, Infrastructure
│   └── tests/                    Testes xUnit (unidade, integração e contrato)
├── IdentityHubClient/            Aplicativo Angular 22
│   ├── src/                      Código do app (core, features, layout, shared)
│   └── e2e/                      Testes end-to-end com Playwright
├── docs/                         Guias, contrato OpenAPI e imagens
└── .github/                      Workflows de CI, segurança e release
```

## Autor

Feito por **Pedro Henrique Lustosa e Silva**: [portfólio](https://pedrolustosa.vercel.app/) e [GitHub](https://github.com/Pedrolustosa).

Distribuído sob a [licença MIT](LICENSE).
