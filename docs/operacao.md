# Operação

[← Voltar ao README](../README.md)

Runbook para quem mantém o IdentityHub em produção: deploy, rotação de chaves, incidentes, monitoramento e backup.

- [Ambientes e configuração](#ambientes-e-configuração)
- [Deploy](#deploy)
- [Rollback](#rollback)
- [Rotação planejada](#rotação-planejada)
- [Diagnóstico do cookie de renovação](#diagnóstico-do-cookie-de-renovação)
- [Incidentes](#incidentes)
- [Monitoramento](#monitoramento)
- [Observabilidade](#observabilidade)
- [Backup e restore](#backup-e-restore)
- [Retenção de tokens](#retenção-de-tokens)
- [Limitações conhecidas](#limitações-conhecidas)

Nos comandos, `<api>` é o endereço da API e `<token>` é o access token de um Admin. Nunca cole chaves, senhas ou tokens em tickets, chats ou neste repositório.

## Ambientes e configuração

A API não inicia se uma regra for violada: ela lista todos os problemas pelo nome da configuração, nunca pelo valor. A referência completa está em [Configuration](configuration.md).

| Variável de ambiente | Desenvolvimento | Produção |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Development` | `Production` |
| `ConnectionStrings__Default` | Opcional (`app.db` na pasta da API) | Caminho em disco persistente |
| `Jwt__Key`, `Jwt__KeyId` | Chave obrigatória; `KeyId` opcional (`k1`) | Chave obrigatória, de um cofre de segredos |
| `Audit__IntegrityKey`, `Audit__IntegrityKeyId` | Opcional: vazia, é derivada de `Jwt:Key` | Obrigatória e diferente de `Jwt:Key` |
| `Oidc__Issuer`, `Oidc__LoginUiUrl` | Opcionais | Obrigatórias, com as URLs públicas em `https` e fora de host local |
| `Oidc__KeysPath` | Opcional (`keys/` na pasta da API) | Pasta persistente e fora da pasta publicada |
| `DataProtection__KeysPath` | Opcional (`keys/dataprotection`) | Pasta persistente das chaves do ASP.NET Data Protection |
| `DataProtection__ProtectionMode` | `None` só em Development | `Certificate` (recomendado) ou `Dpapi` (só Windows) |
| `DataProtection__CertificatePath` / `CertificatePassword` | Quando `Certificate` | PFX e senha; a senha só por segredo externo |
| `Email__Provider`, `Email__Host`, `Email__Port`, `Email__FromAddress` | Opcionais (`Log`) | Obrigatórias (`Smtp`) |
| `Email__Smtp__SecurityMode` | Opcional (`StartTls`); `None` aceito | `StartTls` ou `SslOnConnect`; `None` é recusado |
| `Email__Username`, `Email__Password` | Não usadas com `Log` | Quando o servidor SMTP exige |
| `AllowedHosts`, `Cors__Origins__0` | Opcionais | Obrigatórias. `AllowedHosts` sem `*`, entradas vazias ou hosts locais (`*.dominio` é aceito) |
| `RateLimiting__Enabled` | Opcional | Deve ser `true` |
| `RateLimiting__Ipv6PrefixLength` | Opcional (`64`) | Opcional (`64`, de `48` a `128`) |
| `Registration__RequireEmailConfirmation` | Opcional (`false`) | Opcional (`false`); ver [Email confirmation](authentication.md#email-confirmation) |
| `ForwardedHeaders__KnownProxies__0` | Opcional | Obrigatória atrás de um proxy |
| `App__ClientBaseUrl` | Opcional | URL pública do cliente, em `https` e fora de host local |
| `Backup__Enabled`, `Backup__Path` | Opcionais | Recomendadas; `Path` em outro disco |
| `SeedAdmin__Email`, `SeedAdmin__Password` | Só enquanto não há Admin | Só enquanto não há Admin; remova depois |
| `Ai__Provider`, `Ai__ApiKey` | Opcionais | Opcionais |

Para gerar uma chave, use o comando de [Generating the JWT key](configuration.md#generating-the-jwt-key). Cada chave e cada ambiente têm um valor próprio.

A pasta das chaves OIDC deve ser lida e escrita apenas pela conta que executa a API. No Linux e no macOS, a API já grava cada arquivo com a permissão `0600`. No Windows, aplique a ACL equivalente uma vez:

```powershell
icacls "<pasta das chaves>" /inheritance:r /grant:r "<conta da API>:(OI)(CI)M"
```

## Deploy

O roteiro completo, com a verificação dos pacotes, está em [Releases e implantação](deployment.md#releases-e-implantação).

1. Baixe os pacotes da versão em **Releases** (`IdentityHub-Api-X.Y.Z.zip`, `IdentityHub-Client-X.Y.Z.zip` e `SHA256SUMS`), confira os hashes e o atestado ([como](deployment.md#verificar-o-que-baixou)) e leia o bloco **Mudanças de contrato e de dados** das notas. Os artefatos que o CI gera a cada push em `master` ficam só 7 dias: use-os para testes, não para produção.
2. Gere um backup e anote o nome do arquivo retornado:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/admin/backups
   ```

3. Pare a API. Só pode haver uma instância usando o banco.
4. Substitua a pasta publicada pelo artefato novo. O banco, as chaves OIDC, as chaves do Data Protection, os avatares e os backups devem ficar fora dela. Cookies `IdentityHub.Idp` emitidos antes das claims `tv` e `sid` deixam de valer: cada usuário entra de novo uma vez.
5. Inicie a API. As migrations pendentes são aplicadas na inicialização, pelo `DatabaseInitializer`.
6. Confira no log `APP_STARTED` a versão e o build esperados e aguarde `GET <api>/health/ready` responder `200`. Se o status for `Degraded`, consulte os detalhes em `GET <api>/api/admin/health`.
7. Publique o cliente (o `IdentityHub-Client-X.Y.Z.zip` do release) e ajuste só o `config.json` do ambiente:
   - `{ "apiUrl": "" }` atrás de um proxy reverso na mesma origem (veja [Deployment](deployment.md#client-runtime-configuration));
   - ou `{ "apiUrl": "https://<api-do-ambiente>" }` com CORS na API apontando para a origem exata do cliente.
   Garanta `Cache-Control: no-store` em `config.json` (e em `index.html`). Não é necessário rebuild para promover o artefato entre ambientes.
8. Faça login.

> [!IMPORTANT]
> A migration `HashRefreshTokens` revoga todos os refresh tokens e incrementa o `TokenVersion` de todos os usuários. **Todas as sessões terminam** e os access tokens em circulação passam a ser rejeitados; todo mundo precisa entrar de novo. Backups do banco feitos **antes** dessa migration ainda contêm refresh tokens em texto puro (já revogados no banco novo). Proteja ou descarte esses backups conforme a política de retenção.

> [!IMPORTANT]
> A migration `RevokeRefreshTokensForCookieDelivery` acompanha a entrega do refresh token em cookie `HttpOnly`. Ela revoga todos os refresh tokens ativos e incrementa o `TokenVersion` de todos os usuários, numa só transação e sem mudar o esquema: **este deploy desconecta todo mundo**. O `Down()` dela é vazio de propósito, porque os tokens revogados não podem voltar a valer; o rollback é feito [restaurando o backup](#restaurar) do passo 2. Publique a API e o cliente novos juntos: o cliente antigo não sabe usar o cookie.

## Rollback

1. Pare a API.
2. Se o deploy aplicou alguma migration, [restaure o backup](#restaurar) feito antes dele. As migrations não são desfeitas automaticamente, e a versão anterior não conhece o banco novo. O que foi gravado depois do backup se perde.
3. Se não houve migration, mantenha o banco.
4. Publique os pacotes da versão anterior, da API e do cliente. Eles continuam em **Releases**.
5. Inicie a API, confira a versão no `APP_STARTED` e `/health/ready`.

Para saber se houve migration, veja o bloco **Mudanças de contrato e de dados** das notas do release, que lista as migrations novas desde a versão anterior.

### Reverter uma migration

A recomendação continua sendo **restaurar o backup** feito antes do deploy. Reverter com `dotnet ef database update <migration anterior>` só serve para investigação numa cópia do banco, e o que cada `Down()` faz é este:

| Migration | O que a reversão faz |
|---|---|
| `HashRefreshTokens` | Volta as colunas `Token` e `ReplacedByToken` e o índice único de `Token`. Um hash não volta a ser o token, então cada linha recebe um valor aleatório que não serve como token, perde o sucessor e é **revogada** se ainda estava ativa: todas as sessões terminam e todos entram de novo. Funciona com o banco vazio ou com dados |
| `RevokeRefreshTokensForCookieDelivery` | Nada. Os tokens revogados não voltam a valer |
| `AddLoginThrottles` | Remove a tabela `LoginThrottles` e seus índices; os bloqueios em andamento somem |
| `RemoveOrphanedUserRecords` | Nada. Os registros apagados não voltam |
| `AddUserForeignKeys` | Remove as chaves estrangeiras e o índice `IX_AccessRequests_DeciderId`; as tabelas são recriadas com os mesmos dados |
| `AddPaginationIndexes` | Remove os índices `IX_AspNetUsers_FullName`, `IX_AccessRequests_CreatedAt` e `IX_AccessRequests_Status_CreatedAt`; nenhum dado muda |
| `AddTwoFactorLastStep` | Remove a coluna `TwoFactorLastStep` de `AspNetUsers`; perde-se só o registro do último código de 2FA aceito, e nenhuma chave ou código de recuperação muda |
| `AddOpenAccessRequestUniqueIndex` | Remove o índice `IX_AccessRequests_RequesterId_RoleId`; as solicitações duplicadas que a migration encerrou continuam encerradas |

### Chaves estrangeiras para usuários

As migrations `RemoveOrphanedUserRecords` e `AddUserForeignKeys` ligam `RefreshTokens`, `ApiKeys` e `AccessRequests` à tabela `AspNetUsers`.

> [!WARNING]
> **A primeira apaga dados.** Ela remove os refresh tokens, as chaves de API e as solicitações de acesso cujo usuário não existe mais, e limpa o `DeciderId` das solicitações cujo aprovador não existe mais (o `DeciderEmail` mascarado fica). Faça o [backup](#backup-e-restore) antes do deploy.

Antes de aplicar, conte os órfãos numa cópia do banco:

```sql
SELECT 'RefreshTokens', COUNT(*) FROM RefreshTokens WHERE UserId NOT IN (SELECT Id FROM AspNetUsers)
UNION ALL SELECT 'ApiKeys', COUNT(*) FROM ApiKeys WHERE UserId NOT IN (SELECT Id FROM AspNetUsers)
UNION ALL SELECT 'AccessRequests', COUNT(*) FROM AccessRequests WHERE RequesterId NOT IN (SELECT Id FROM AspNetUsers)
UNION ALL SELECT 'AccessRequests (aprovador)', COUNT(*) FROM AccessRequests
  WHERE DeciderId IS NOT NULL AND DeciderId NOT IN (SELECT Id FROM AspNetUsers);
```

Se houver solicitações órfãs que precisem ser guardadas, exporte-as antes. A segunda migration recria as três tabelas com `PRAGMA foreign_keys`, que o SQLite não aceita dentro de uma transação, e o EF avisa disso ao aplicá-la: se o processo cair no meio, restaure o backup em vez de tentar de novo. Depois da segunda migration, excluir um usuário remove os refresh tokens e as chaves de API dele, e é recusado enquanto houver solicitações de acesso em que ele pediu ou decidiu. A aplicação não exclui usuários: só os desativa.

## Rotação planejada

### Chave JWT

Ninguém é desconectado: os tokens antigos continuam válidos até expirar.

1. Gere uma chave nova.
2. Mova a chave atual para a lista de anteriores e configure a nova com outro `KeyId`:

   ```text
   Jwt__KeyId=k2
   Jwt__Key=<chave nova>
   Jwt__PreviousKeys__0__KeyId=k1
   Jwt__PreviousKeys__0__Key=<chave anterior>
   ```

3. Reinicie a API. Os tokens novos já saem com o `kid` novo.
4. Depois de `Jwt:AccessTokenMinutes` mais 5 minutos (20 minutos com o valor padrão), remova os itens `Jwt__PreviousKeys__*` e reinicie.

A API só aceita tokens `HS256` cujo `kid` seja o da chave ativa ou o de uma das anteriores. Um token sem `kid`, ou com um `kid` que saiu da configuração, recebe `401`.

Não reutilize um `KeyId`. Em Development, com `Audit:IntegrityKey` vazia, trocar `Jwt:Key` também muda a chave derivada da auditoria, e a verificação dos registros antigos passa a falhar. Configure uma `Audit:IntegrityKey` própria antes da troca.

### Chave de integridade da auditoria

1. Verifique a cadeia antes da troca, para não confundir um problema antigo com a rotação:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/audit-logs/verify
   ```

2. Configure a chave nova e mantenha a anterior:

   ```text
   Audit__IntegrityKeyId=k2
   Audit__IntegrityKey=<chave nova>
   Audit__PreviousIntegrityKeys__0__KeyId=k1
   Audit__PreviousIntegrityKeys__0__Key=<chave anterior>
   ```

3. Reinicie a API e verifique a cadeia de novo.

As chaves anteriores ficam na lista **enquanto existirem registros selados com elas**. Sem a chave, a verificação para no primeiro registro com o motivo `unknown_key`.

### Chaves OIDC

1. No cliente, abra **Aplicativos OIDC** e use **Rotacionar chaves**, ou chame a API:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/oidc/keys/rotate
   ```

2. Confira em `<api>/.well-known/jwks` a chave nova e a anterior.

Não é preciso reiniciar. As chaves anteriores ficam retidas por `Oidc:RetiredKeyRetentionDays` (35 dias): continuam publicadas e validando os tokens já emitidos. Uma tarefa diária remove as vencidas. Com `Oidc:KeyRotationDays` maior que zero, a mesma tarefa também faz a rotação, registrada na auditoria com o ator `system`.

Faça uma cópia da pasta das chaves depois de cada rotação.

### SMTP e IA

1. Crie a credencial nova no provedor, sem apagar a antiga.
2. Troque `Email__Password` (e `Email__Username`, se mudou) ou `Ai__ApiKey` e reinicie a API.
3. Teste com uma redefinição de senha ou uma pergunta ao assistente.
4. Apague a credencial antiga no provedor.

## Diagnóstico do cookie de renovação

O refresh token chega ao navegador só no cookie `HttpOnly` (`__Secure-IdentityHub.Refresh`, ou `IdentityHub.Refresh` em Development sem HTTPS). Nunca copie o valor do cookie para chamados, logs ou capturas de tela: ele vale como a sessão.

| Sintoma | Causa provável | O que conferir |
|---|---|---|
| O login funciona, mas recarregar a página volta para o login | O navegador não guardou ou não enviou o cookie | Nas ferramentas do navegador, na resposta do login: `Set-Cookie` presente e sem aviso de bloqueio. Cliente e API no mesmo site com `SameSite=Strict`, ou o opt-in de `SameSite=None` ([topologias](deployment.md#refresh-cookie)). `https` nos dois lados fora de Development. O `Path` precisa cobrir `/api/auth` depois do proxy |
| `refresh-token` responde `401` com `refresh_token_missing` | O pedido chegou sem cookie | Um proxy que remove `Cookie`, um `PathBase` diferente do usado ao criar o cookie, ou dados do site apagados. Não é medido nem auditado |
| `refresh-token` ou `logout` responde `403` com `csrf_rejected` | Uma das [checagens entre sites](authentication.md#cross-site-protection) falhou | O log `REFRESH_CSRF_REJECTED` traz a regra. `origin`: a origem do cliente falta em `Cors:Origins`. `client_header`: um proxy removeu `X-IdentityHub-Client` ou o pedido não veio do cliente web |
| Chamadas da API falham no navegador com erro de CORS | Credenciais sem origem explícita | `Cors:Origins` com a origem exata do cliente e o proxy repassando `Access-Control-Allow-Credentials` |
| A tela "Não foi possível restaurar sua sessão" | A renovação no carregamento recebeu erro de rede, `429` ou `5xx` | `/health/ready`, `HTTP_REQUEST` com status `429`/`5xx` em `refresh-token`. O cookie foi mantido; o botão **Tentar novamente** repete a renovação |

O valor `csrf_rejected` da tag `result` de `identityhub.auth.refresh` acompanha o log `REFRESH_CSRF_REJECTED`.

## Incidentes

Em qualquer incidente, anote os horários em UTC e guarde os logs e uma cópia do banco **antes** de alterar algo.

### Chave JWT vazada

Quem tem a chave consegue criar tokens para qualquer usuário.

1. Gere uma chave nova e configure `Jwt__Key` e `Jwt__KeyId` **sem** colocar a chave vazada em `PreviousKeys`. Se ela já estiver na lista, remova.
2. Reinicie a API. Todos os access tokens emitidos até aqui deixam de valer.
3. Entre de novo e faça a [revogação total](#revogação-total).
4. Investigue a auditoria desde a data provável do vazamento: papéis atribuídos, usuários reativados, chaves de API e aplicativos OIDC criados.
5. Revogue o que não for reconhecido e troque os outros segredos guardados no mesmo lugar.

### Chave de integridade vazada

A chave não dá acesso ao sistema, mas, junto com a escrita no banco, permite refazer a cadeia.

1. Verifique a cadeia e guarde uma cópia do banco fora do servidor.
2. Anote a sequência e o hash do registro mais recente, na tela **Auditoria**.
3. [Rotacione a chave](#chave-de-integridade-da-auditoria), mantendo a vazada em `PreviousIntegrityKeys`: ela ainda é necessária para verificar os registros antigos.
4. A partir daí, os registros até a sequência anotada só são confiáveis quando comparados com a cópia guardada.
5. Compare os registros do período suspeito com um backup anterior ao vazamento.

### Chaves OIDC vazadas

Quem tem a chave de assinatura consegue se passar por qualquer usuário nos aplicativos conectados. Rotacionar não basta, porque a chave antiga continua publicada durante a retenção.

1. Rotacione as chaves. Esse passo dá um par novo à API.
2. Reduza a retenção a zero para as chaves vazadas. O valor de `Oidc:RetiredKeyRetentionDays` não pode ser menor que a vida do token mais longo, então a remoção é manual: pare a API, apague de `keys.json` os itens com `"status": "Retained"`, apague os arquivos `.pem` citados neles e inicie a API.
3. Confira em `<api>/.well-known/jwks` que só a chave nova é publicada.
4. Avise os responsáveis pelos aplicativos: os tokens antigos deixam de valer, os usuários entram de novo e o cache do JWKS de cada aplicativo precisa ser renovado.
5. Corrija a permissão da pasta das chaves e descubra como ela foi lida.

### Suspeita de adulteração da auditoria

1. Não reinicie a API nem altere o banco. Copie o arquivo do banco, os arquivos `-wal` e `-shm` ao lado dele e os logs.
2. Execute a verificação e anote a sequência e o motivo ([significado dos motivos](administration.md#integrity)).
3. Se o motivo for `unknown_key`, confira primeiro se falta uma chave em `Audit:PreviousIntegrityKeys`.
4. Compare os registros próximos à sequência com o backup mais recente em que a verificação passa.
5. Trate o servidor como comprometido se houve escrita direta no banco: troque todas as chaves e faça a [revogação total](#revogação-total).

### Credencial de Admin comprometida

1. Com outro Admin, desative a conta. As sessões dela terminam na hora.
2. Revise a auditoria dessa conta: usuários, papéis, chaves de API, aplicativos OIDC e rotações.
3. Desfaça o que não for reconhecido. Se não der para ter certeza do alcance, faça a [revogação total](#revogação-total).
4. Reative a conta só depois de a pessoa redefinir a senha pelo link de recuperação, que funciona com a conta desativada. No primeiro acesso, ela deve desativar e configurar de novo a verificação em duas etapas.

Se esse for o único Admin, ele não pode ser desativado: troque a senha imediatamente, o que encerra as sessões da conta, e crie um segundo Admin.

### Revogação total

Desconecta todos os usuários. No cliente, em **Sessões ativas**, use **Revogar todas** e digite a palavra pedida. Pela API:

```bash
curl -X POST -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{"keepCurrentSession": true}' <api>/api/admin/security/revoke-all-sessions
```

Com `keepCurrentSession` em `true`, só a sua sessão da API continua. A operação também incrementa o `TokenVersion` de todos, encerra o cookie do provedor OIDC (`IdentityHub.Idp`) na próxima validação e revoga tokens e autorizações OpenIddict já emitidos aos aplicativos. Access tokens JWT dos aplicativos continuam válidos até expirarem (padrão `Oidc:AccessTokenLifetimeMinutes` = 15), a menos que o aplicativo use introspecção. As chaves de API de **todos** os usuários são revogadas na mesma transação, com um único evento `ApiKeysRevoked` (motivo `all_sessions_revoked`): depois disso, toda integração precisa de uma chave nova ([detalhes](authentication.md#session-revocation)).

### Sessão do provedor OIDC e tokens dos aplicativos

O cookie `IdentityHub.Idp` guarda o identificador do usuário, a hora do login, a claim `tv` (versão do token) e a claim `sid` (sessão do IdentityHub que abriu o cookie). Em cada uso em `/connect/authorize`, a validação central confere, em uma única consulta ao banco e sem cache, se a conta está ativa, se `tv` ainda é a versão atual e se a sessão continua ativa. Cookies antigos sem `tv` ou sem `sid` são rejeitados uma vez após o deploy destas regras.

| Evento | Sessão da API | Cookie `IdentityHub.Idp` | Tokens / autorizações dos apps OIDC |
|---|---|---|---|
| Troca ou redefinição de senha | Encerrada | Rejeitado (`tv`) | Revogados por sujeito |
| Desativação do usuário | Encerrada | Rejeitado (`tv` + inativo) | Revogados por sujeito |
| Revogação total de emergência | Encerrada (exceto a atual se pedida) | Rejeitado (`tv`) | Revogados para todos |
| Mudança de perfil / permissões / 2FA | Access token da API fica desatualizado | Rejeitado (`tv`) | **Não** revogados |
| Encerramento de uma sessão ou das outras (`DELETE /api/sessions/...`) | Só as sessões escolhidas são encerradas | Rejeitado (`sid`) nas sessões encerradas; os das demais continuam | **Não** revogados |
| Expiração da sessão ou reuso de refresh token | Encerrada | Rejeitado (`sid`) | **Não** revogados |
| Logout no cliente | Encerrada | Apagado (`DELETE /api/oidc/session`) e rejeitado (`sid`) se alguém guardou uma cópia | Autorizações do app permanecem até o app pedir logout |

Cookies emitidos antes desta versão precisam de um novo login. Sem as chaves do Data Protection no restore, links de redefinição e o cookie do provedor deixam de valer.

## Monitoramento

### Probes

| Endpoint | Quem pode ver | Resposta |
|---|---|---|
| `GET /health/live` | Todos | `200` enquanto o processo responde. Não verifica dependências |
| `GET /health/ready` | Todos | `200` com `Healthy` ou `Degraded`, `503` com `Unhealthy`. Só o status, sem detalhes |
| `GET /api/admin/health` | Admin | Sempre `200`, com o status, a duração e a descrição de cada verificação |

Reinicie o processo com base em `live`; decida se ele recebe tráfego com base em `ready`.

| Verificação | Falha com | Motivo |
|---|---|---|
| `database` | `Unhealthy` | O banco não responde |
| `migrations` | `Unhealthy` | Há migrations pendentes |
| `keys` | `Unhealthy` | Falta a chave JWT ou uma chave OIDC ativa |
| `storage` | `Unhealthy` | A pasta do banco, a das chaves OIDC ou a do Data Protection não aceita escrita |
| `email` | `Degraded` | A configuração de SMTP está incompleta |
| `backup` | `Degraded` | O último backup falhou ou tem o dobro do intervalo configurado |
| `token-cleanup` | `Degraded` | A última limpeza bem-sucedida tem mais de `3 × Cleanup:IntervalHours` (só se `Cleanup:Enabled`) |
| `audit` | `Degraded` | A cadeia está quebrada ou houve falha de escrita na última hora |

- Cada verificação tem no máximo 3 segundos, e o resultado vale por 5 segundos.
- As probes não contam no limite de requisições e não aparecem no log.
- `AllowedHosts` também vale para elas: envie um `Host` permitido, ou a resposta é `400`.
- A API redireciona HTTP para HTTPS. Chame as probes por HTTPS ou por um [proxy confiável](deployment.md#trusted-proxies) que envie `X-Forwarded-Proto: https`.

### Alertas

As mensagens abaixo são estáveis e podem ser usadas em alertas:

| Mensagem | Nível | O que fazer |
|---|---|---|
| `AUDIT_WRITE_FAILED` | Error | Verificar disco e banco. As operações críticas estão sendo recusadas com `503` |
| `AUDIT_INTEGRITY_BROKEN` | Error | Seguir [Suspeita de adulteração](#suspeita-de-adulteração-da-auditoria) |
| `AUDIT_CHAIN_UNSEALED_ROWS` | Warning | Aparece na inicialização, com a quantidade, quando a cadeia já existe e há registros sem hash. Eles não são selados e a verificação falha. Seguir [Suspeita de adulteração](#suspeita-de-adulteração-da-auditoria); não há comando para selar de novo |
| `AUDIT_CHAIN_BACKFILLED` | Information | Registros selados na inicialização. Só é esperado na primeira subida depois de atualizar um banco anterior à cadeia. Em um banco que já tinha cadeia, seguir [Suspeita de adulteração](#suspeita-de-adulteração-da-auditoria) |
| `AUDIT_VERIFICATION_FAILED` | Error | A verificação periódica não conseguiu rodar |
| `BACKUP_FAILED` | Error | Verificar espaço e permissão em `Backup:Path`. Nova tentativa em 1 hora |
| `BACKUP_DISABLED` | Warning | Aparece na inicialização, fora de Development, quando o backup está desligado |
| `OIDC_KEY_MAINTENANCE_FAILED` | Error | A rotação ou a remoção diária de chaves OIDC falhou |
| `OIDC_KEY_FILE_NOT_REMOVED` | Warning | Uma chave fora de uso ficou no disco. Apagar o arquivo à mão |
| `SESSION_VALIDATION_FAILED` | Error | O estado das sessões não pôde ser lido; as requisições recebem `503` |
| `REFRESH_TOKEN_REUSE_DETECTED` | Warning | Reuso de refresh token fora da tolerância. Verificar a sessão na auditoria, contatar o usuário e considerar [revogação total](#revogação-total) se o alcance for incerto |
| `REFRESH_CSRF_REJECTED` | Warning | `refresh-token` ou `logout` recusado pelas [checagens entre sites](authentication.md#cross-site-protection), com o campo `CsrfRule` (`client_header`, `sec_fetch_site` ou `origin`). Picos de `origin` depois de um deploy costumam ser `Cors:Origins` sem a origem do cliente; fora disso, uma página de outro site tentando usar o cookie |
| `REFRESH_COOKIE_CROSS_SITE` | Warning | Aparece na inicialização, fora de Development, com `Auth:RefreshCookie:SameSite = None`. Risco aceito; veja [Refresh cookie](deployment.md#refresh-cookie) |
| `CLEANUP_FAILED` | Error | A limpeza periódica de tokens falhou. Verificar disco, banco e logs; a API continua no ar |
| `EMAIL_DELIVERY_FAILED` | Error | Um e-mail falhou depois de 4 tentativas (espera de 1, 5 e 30 s). A mensagem traz o tipo, o destinatário mascarado e o tipo da exceção. Verificar o servidor SMTP, a credencial e `Email:Smtp:SecurityMode`. O usuário precisa pedir de novo |
| `EMAIL_QUEUE_FULL` | Error | A fila de e-mails (1000 mensagens) está cheia e a mensagem foi descartada; a resposta HTTP não muda. Indica SMTP lento ou fora do ar, ou um volume anormal de pedidos |
| `EMAIL_QUEUE_CLOSED` | Warning | Um e-mail foi pedido durante o desligamento da API e não foi enfileirado |
| `REGISTRATION_ENUMERATION_OPEN` | Warning | Aparece na inicialização, fora de Development, com o cadastro público aberto (`Registration:PublicEnabled = true`) e `Registration:RequireEmailConfirmation = false`: o cadastro revela se um e-mail já tem conta. Fechar o cadastro ou ligar a confirmação remove o aviso |
| `TOTP_KEYS_PROTECTED` | Information | Aparece na primeira subida depois da atualização, com `count` (chaves TOTP em texto puro que foram cifradas) e `failed`. Nas subidas seguintes não aparece. `failed` maior que zero: conferir as chaves do Data Protection |
| `SMTP_SECURITY_MODE_PORT_MISMATCH` | Warning | Aparece na inicialização, fora de Development: `StartTls` com a porta 465, ou `SslOnConnect` com 587 ou 25. Conferir a porta e o modo |
| `KEYRING_PERMISSIONS_NOT_APPLIED` | Warning | Só em Linux e macOS (no Windows a permissão Unix não se aplica e nada é registrado). A API não conseguiu restringir ao próprio usuário a pasta (`target=directory`, ao subir) ou os arquivos (`target=files`, ao subir e quando a chave de bloqueio de login é recriada) das chaves do Data Protection. A mensagem traz só o tipo da exceção. A API continua; as chaves funcionam, mas podem estar legíveis por outros usuários da máquina. Conferir dono e permissões de `DataProtection:KeysPath` (volume somente leitura, outro dono, sistema de arquivos sem permissões Unix) |
| `LOGIN_THROTTLE_KEY_REGENERATED` | Warning | A chave que protege os identificadores do [bloqueio de login](#tabela-de-bloqueio-de-login) existia, mas não pôde ser lida (`reason` é o tipo da exceção ou `InvalidLength`), e uma nova foi criada. **As contagens e os bloqueios em andamento recomeçam do zero.** A causa costuma ser o anel de chaves do Data Protection trocado ou perdido; nesse caso os códigos dos apps autenticadores também deixam de valer (ver [O que salvar](#o-que-salvar)). Restaurar o anel de chaves junto com o banco evita as duas coisas |
| `API_KEY_USAGE_NOT_RECORDED` | Warning | O último uso de uma chave de API não pôde ser gravado. A autenticação segue normalmente. A gravação é tentada no máximo uma vez por minuto por chave; repetições indicam banco indisponível ou travado |
| `ACCESS_EXPIRATION_ITEM_FAILED` | Error | Um acesso temporário não pôde ser encerrado na varredura; os outros seguem. A próxima varredura tenta de novo o que não foi encerrado. Verificar banco e auditoria |
| `ACCESS_EXPIRATION_SWEEP_FAILED` | Error | A varredura inteira falhou e roda de novo no próximo intervalo. Enquanto falhar, acessos temporários vencidos continuam valendo. Verificar banco |

Nenhuma dessas mensagens leva o objeto da exceção, a mensagem dela, a pilha, caminhos ou chaves: só a mensagem estável e o tipo da exceção. O teste `LogHygieneTests` falha se uma chamada de log em `src/` receber a exceção.

`BACKUP_COMPLETED` (Information) confirma cada backup. Um dia sem essa mensagem também merece um alerta. `CLEANUP_COMPLETED` (Information) confirma cada limpeza (quantidades e duração). Um intervalo sem essa mensagem, com `Cleanup:Enabled`, degrada o `ready`.

Acompanhe ainda:

- **Picos de `429`** em `HTTP_REQUEST`: força bruta, um cliente em loop ou um proxy fora de `KnownProxies`, que faz todos os usuários dividirem o mesmo limite.
- **Limites por prefixo IPv6.** Clientes IPv6 são contados pelo prefixo de `RateLimiting:Ipv6PrefixLength` bits (padrão `/64`, aceito de `48` a `128`); IPv4, pelo endereço inteiro. Um `/64` costuma ser uma única casa ou servidor, que pode trocar de endereço à vontade dentro dele, por isso conta como um cliente só. O custo: usuários atrás do mesmo `/64` (uma rede corporativa ou de operadora que distribui endereços de um só prefixo) dividem o limite. Se isso causar `429` legítimos, aumente o prefixo (por exemplo `/96`) ou os limites; reduzir para `/56` ou `/48` aperta o cerco a quem tem um bloco maior, à custa de mais usuários dividindo o mesmo limite.
- **Picos de `401`** e de `ACCESS_TOKEN_REJECTED` com `session_revoked`: esperados depois de uma revogação; fora disso, podem ser tokens copiados em uso.

No E2E, o diagnóstico da API de teste mostra códigos de saída acima de 255 também em hexadecimal, por exemplo `exit=3762504530 (0xE0434352)`, que no Windows é exceção .NET não tratada (porta ocupada, por exemplo). Ver [Diagnóstico da API de teste](qualidade.md#diagnóstico-da-api-de-teste).

### Correlação de logs

Fora de Development, cada linha de log é um JSON, com horário em UTC. Toda requisição gera uma linha `HTTP_REQUEST` com método, rota, status, duração e `correlationId`. A URL, a query string, os cabeçalhos e o corpo nunca são registrados.

- O cliente envia um `X-Correlation-Id` por requisição, e a API o devolve no cabeçalho da resposta e em `correlationId` nos erros. Um valor ausente ou inválido é substituído.
- Em um erro do servidor, o usuário vê um **código de suporte**. Esse é o `correlationId`.
- Busque por ele para ver todas as linhas daquela requisição. Nos escopos há também `TraceId`, `UserId` e `SessionId` (os 8 primeiros caracteres).

## Observabilidade

A API pode enviar métricas e traces para um coletor OpenTelemetry por OTLP. A telemetria vem **desligada**. Ligada, ela só envia dados: não cria endpoint `/metrics` nem outro endpoint, não muda rotas, respostas ou cabeçalhos, e um coletor fora do ar não afeta as requisições nem os health checks (não há verificação de saúde para o coletor). Os logs continuam saindo só pelo `ILogger`, como descrito em [Correlação de logs](#correlação-de-logs).

### Como ligar

| Chave | Padrão | Produção |
|---|---|---|
| `Telemetry:Enabled` | `false` | `true` |
| `Telemetry:ServiceName` | `identityhub-api` | Manter, ou o nome usado nos painéis |
| `Telemetry:Otlp:Endpoint` | vazio | URL `https` do coletor, por exemplo `https://otel.exemplo.com:4318` |
| `Telemetry:Otlp:Protocol` | `HttpProtobuf` | `HttpProtobuf` (porta 4318) ou `Grpc` (porta 4317) |
| `Telemetry:Otlp:AllowInsecureEndpoint` | `false` | `false` |
| `Telemetry:TraceSampleRatio` | `0.1` | De `0` a `1`. `0.1` guarda 1 trace em cada 10 |
| `Telemetry:MetricExportIntervalSeconds` | `60` | De `5` a `300` |

- **Endereço.** Informe a base do coletor. Com `HttpProtobuf`, a API acrescenta `/v1/traces` e `/v1/metrics`, mantendo um caminho base (coletor atrás de proxy, como `https://proxy/otlp`). Um endereço que já termina em `/v1/traces` ou `/v1/metrics` é reduzido à base. Com `Grpc`, o endereço é usado como está.
- **HTTPS.** Fora de Development, o endereço precisa ser `https`. A exceção é um coletor local (`localhost`, `127.0.0.1`, `::1`, `*.localhost`, `*.local`, a mesma regra de host local do resto da validação), aceito em `http` em qualquer ambiente. `AllowInsecureEndpoint = true` libera `http` para um coletor remoto e gera o aviso `TELEMETRY_INSECURE_ENDPOINT` na inicialização, sem o endereço.
- **Credenciais do coletor.** Chaves de API de provedores vão na variável de ambiente padrão `OTEL_EXPORTER_OTLP_HEADERS` (`nome=valor`, vários separados por vírgula) ou em user-secrets, nunca em `appsettings`. A API não registra esse valor. Um endereço com usuário e senha na URL é recusado.
- **Validação.** Endereço ausente ou inválido, protocolo desconhecido, razão de amostragem ou intervalo fora da faixa impedem a subida, como as demais regras de configuração. Com `Telemetry:Enabled = false`, nada é validado e o SDK não é registrado.
- **Recurso.** Cada sinal leva `service.name`, `service.version` (versão do assembly, sem hash de commit) e `deployment.environment`. Nenhum nome de máquina ou outro atributo do host.
- **Amostragem.** `ParentBased(TraceIdRatioBased(TraceSampleRatio))`: se quem chama já decidiu (cabeçalho `traceparent`), a decisão é mantida.

### Métricas

Instrumentos próprios, no meter `IdentityHub`:

| Instrumento | Tipo | Tags | O que indica |
|---|---|---|---|
| `identityhub.auth.logins` | Contador | `result`: `success`, `invalid_credentials`, `inactive`, `locked`, `two_factor_required`, `email_not_confirmed` | Resultado final de cada `POST /api/auth/login`. E-mail inexistente conta como `invalid_credentials` |
| `identityhub.auth.login.duration` | Histograma (s) | `result` | Duração do caso de uso de login |
| `identityhub.auth.refresh` | Contador | `result`: `success`, `expired`, `invalid`, `reused`, `unavailable`, `csrf_rejected` | Uma medição por pedido de renovação. `invalid` inclui token desconhecido, revogado e usuário inativo. `csrf_rejected` conta os pedidos de `refresh-token` e `logout` recusados pelas checagens entre sites. Um pedido sem cookie (`refresh_token_missing`) não é medido |
| `identityhub.auth.lockouts` | Contador | — | Bloqueios iniciados depois de tentativas erradas (senha ou código), por identificador e conexão. Não identifica a conta nem o IP |
| `identityhub.auth.unknown_account_audit_suppressed` | Contador | — | Logins falhos com conta inexistente que ficaram fora da auditoria depois do teto por conexão (inclui o que gerou `security.login_flood_detected`). Não identifica o identificador nem o IP |
| `identityhub.auth.two_factor_failures` | Contador | — | Códigos de dois fatores ou de recuperação errados, no login e nas rotas que pedem o código |
| `identityhub.auth.password_changes` | Contador | `source`: `change`, `reset` | Trocas e redefinições concluídas |
| `identityhub.security.refresh_reuse_detected` | Contador | — | Reuso de refresh token fora da tolerância (sessão revogada) |
| `identityhub.security.privilege_escalation_blocked` | Contador | `operation`: `grant_permissions`, `modify_admin_account`, `approve_access_request`, `set_user_status`, `remove_user_role`, `remove_role_permissions`, `make_role_requestable`, `delete_role`, `change_public_role`, `reset_two_factor` | Operações negadas pela política de privilégio |
| `identityhub.security.api_keys_revoked` | Contador | `reason`: `password_changed`, `password_reset`, `all_sessions_revoked`, `user_deactivated`, `two_factor_reset` | Chaves de API revogadas junto com outras credenciais |
| `identityhub.access_requests` | Contador | `event`: `created`, `approved`, `denied`, `cancelled`, `revoked`, `expired` | Transições das solicitações de acesso temporário |
| `identityhub.audit.write_failures` | Contador | — | Eventos de auditoria que não foram gravados |
| `identityhub.audit.integrity_broken` | Contador | — | Verificações que encontraram a cadeia quebrada |
| `identityhub.audit.write.duration` | Histograma (s) | — | Duração de cada transação auditada, incluindo a espera pelo lock da cadeia |
| `identityhub.email.queue.length` | Gauge | — | E-mails esperando na fila |
| `identityhub.email.delivery_failures` | Contador | — | E-mails descartados depois da última tentativa |
| `identityhub.email.queue_full` | Contador | — | E-mails recusados com a fila cheia |
| `identityhub.backup.runs` | Contador | `result`: `success`, `failure` | Cada backup executado (agendado ou pelo endpoint) |
| `identityhub.backup.last_success_age` | Gauge (s) | — | Idade do último backup bem-sucedido. Sem valor com o backup desligado ou antes do primeiro |
| `identityhub.cleanup.runs` | Contador | `result`: `success`, `failure` | Cada limpeza de tokens. Uma falha só na parte OIDC conta como `failure` |
| `identityhub.cleanup.deleted` | Contador | `kind`: `refresh_tokens`, `oidc` | Itens removidos pela limpeza |

Também são exportados os meters do próprio .NET, sem instrumentação extra:

| Meter | Para que serve |
|---|---|
| `Microsoft.AspNetCore.Hosting` | `http.server.request.duration` por rota, método e status: latência e taxa de `5xx` |
| `Microsoft.AspNetCore.RateLimiting` | `aspnetcore.rate_limiting.requests`, por política. `aspnetcore.rate_limiting.result` diferente de `acquired` é uma rejeição (`429`) |
| `Microsoft.AspNetCore.Authentication` | Autenticações e desafios por esquema |
| `Microsoft.AspNetCore.Server.Kestrel` | Conexões abertas e duração |
| `System.Net.Http` | Chamadas de saída, como a do assistente de IA |
| `System.Runtime` | Memória, GC, threads e CPU |

### Spans

| Span | Onde | Tags próprias |
|---|---|---|
| Requisição HTTP | Instrumentação do ASP.NET Core | `identityhub.correlation_id`, o mesmo `correlationId` dos logs e do `ProblemDetails` |
| Chamada HTTP de saída | Instrumentação do `HttpClient` | Padrão do pacote |
| `auth.refresh` | Renovação de token | Resultado |
| `audit.write` | Transação auditada | Resultado e código de erro |
| `audit.verify` | Verificação da cadeia (periódica ou pelo endpoint) | `identityhub.audit.checked` |
| `email.send` | Entrega de um e-mail pela fila | `identityhub.email.kind`, `identityhub.email.attempts` |
| `cleanup.run` | Limpeza de tokens | `identityhub.cleanup.refresh_tokens`, `identityhub.cleanup.oidc` |
| `backup.run` | Backup do SQLite | Resultado |
| `oidc_keys.maintenance` | Rotação e remoção diária de chaves OIDC | Resultado |
| `access_requests.expire` | Expiração de acessos temporários | `identityhub.access_requests.expired` |

- Todo span próprio leva `identityhub.result` (`ok` ou `error`). Numa falha, o status é `Error` sem descrição, com o código estável em `identityhub.error_code` ou o tipo da exceção em `error.type`. A mensagem da exceção nunca é registrada.
- Consultas ao banco não viram spans (não há instrumentação do EF Core, que registraria o SQL).
- Não geram trace: `/health/live`, `/health/ready`, preflight de CORS (`OPTIONS` com `Access-Control-Request-Method`) e pedidos do service worker (cabeçalho `Service-Worker`, `ngsw.json`, `ngsw-worker.js`).
- Redação nas requisições, com `OpenTelemetry.Instrumentation.AspNetCore` 1.20.2: `RecordException = false`, e `EnrichWithHttpRequest` remove `url.query`, `user_agent.original`, `client.address` e `client.port`. Nas chamadas de saída, com `OpenTelemetry.Instrumentation.Http` 1.20.2: `RecordException = false`, e a query string em `url.full` fica redigida pelo padrão do pacote.

### Alertas recomendados

Os números são pontos de partida. Calibre cada um com a linha de base real, depois de algumas semanas em produção.

| Instrumento | Condição sugerida | O que fazer |
|---|---|---|
| `identityhub.audit.write_failures` | Qualquer aumento (crítico) | Igual a `AUDIT_WRITE_FAILED`: verificar disco e banco. As operações críticas estão sendo recusadas com `503` |
| `identityhub.audit.integrity_broken` | Qualquer aumento (crítico) | Seguir [Suspeita de adulteração](#suspeita-de-adulteração-da-auditoria) |
| `identityhub.security.refresh_reuse_detected` | Mais de 3 vezes a média horária dos últimos 7 dias | Igual a `REFRESH_TOKEN_REUSE_DETECTED`: verificar as sessões na auditoria e considerar [revogação total](#revogação-total) |
| `identityhub.backup.last_success_age` | Acima de `2 × Backup:IntervalHours × 3600`, ou sem valor com o backup ligado | Igual a `BACKUP_FAILED`: espaço e permissão em `Backup:Path` |
| `identityhub.email.queue_full` | Qualquer aumento | Igual a `EMAIL_QUEUE_FULL`: SMTP lento ou fora do ar, ou volume anormal de pedidos |
| `identityhub.email.delivery_failures` | Mais de 5 em 15 minutos | Igual a `EMAIL_DELIVERY_FAILED`: servidor SMTP, credencial e `Email:Smtp:SecurityMode` |
| `identityhub.email.queue.length` | Acima de 500 por 10 minutos | A fila não está sendo esvaziada; ver o SMTP antes que ela encha |
| `identityhub.cleanup.runs{result=failure}` | Duas execuções seguidas com falha | Igual a `CLEANUP_FAILED`: disco, banco e logs |
| `identityhub.auth.logins{result=invalid_credentials}` ou `{result=locked}`, e `identityhub.auth.lockouts` | Mais de 3 vezes a média do mesmo horário na semana anterior, por 15 minutos | Indício de força bruta ou de credential stuffing. Ver os eventos `LoginFailed` e `LoginBlocked` na auditoria e os `429` abaixo (`login_temporarily_blocked` é o bloqueio por identificador e conexão) |
| `identityhub.auth.unknown_account_audit_suppressed` | Qualquer aumento sustentado por 15 minutos | Enxurrada de logins com contas inexistentes. Ver os eventos `LoginBlocked` com `security.login_flood_detected` (o IP da conexão está no evento) e os `429` do limite por conexão |
| `identityhub.security.privilege_escalation_blocked` | Qualquer aumento | Ver na auditoria os eventos `PrivilegeEscalationBlocked` e `AdminAccountProtected` e quem os gerou |
| `identityhub.auth.refresh{result=unavailable}` | Qualquer aumento | A auditoria recusou a revogação de um reuso. Mesma ação de `AUDIT_WRITE_FAILED` |
| `aspnetcore.rate_limiting.requests` com resultado diferente de `acquired` | Mais de 5% das requisições por 10 minutos | Mesma análise dos [picos de `429`](#alertas): força bruta, cliente em loop ou proxy fora de `KnownProxies` |
| `http.server.request.duration` com `http.response.status_code` ≥ 500 | Mais de 1% das requisições por 5 minutos | Buscar o `correlationId` dos erros nos logs. Um span com `identityhub.correlation_id` leva ao trace |

### Verificar localmente sem coletor

Os instrumentos próprios existem mesmo com `Telemetry:Enabled = false`. Para vê-los sem coletor, use a ferramenta externa [`dotnet-counters`](https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters), que não faz parte do projeto:

```bash
dotnet-counters monitor --name IdentityHub.Api --counters IdentityHub
```

Para testar o envio, suba um coletor local e use `Telemetry:Otlp:Endpoint = http://localhost:4318`. O coletor e os painéis ficam com quem opera: o projeto não traz coletor nem painéis, e o [`compose.yaml`](deployment.md#docker) sobe só a API e o cliente, para uso local.

### Privacidade

A telemetria **nunca** contém: e-mail, nome, id de usuário ou de sessão, endereço IP, user agent, token, hash, chave, senha, corpo ou cabeçalhos de requisição (inclusive `Authorization`), query string, texto de consulta SQL ou mensagem de exceção.

- As tags das métricas aceitam só as chaves `result`, `source`, `operation`, `kind`, `event` e `reason`, com valores fixos do código. Um teste falha se surgir outra chave, ou um valor com `@`, endereço IP ou GUID.
- O correlation id aparece só nos traces, nunca nas métricas. Ele é gerado pela API ou enviado pelo cliente, aceito só com letras, números, `_`, `.` e `-`, até 64 caracteres.

### Logs estáveis e métricas

| Mensagem | Instrumento | Onde é contado |
|---|---|---|
| `AUDIT_WRITE_FAILED` | `identityhub.audit.write_failures` | `AuditFailureReporter.Report`, a única origem da mensagem (gravação avulsa, transação auditada e espera do lock esgotada) |
| `AUDIT_INTEGRITY_BROKEN` | `identityhub.audit.integrity_broken` | `AuditIntegrityVerifier.VerifyAsync` |
| `BACKUP_FAILED` | `identityhub.backup.runs{result=failure}` | `SqliteBackupService.RunAsync`. A mesma mensagem, na leitura do último backup ao iniciar, não é uma execução e não conta |
| `BACKUP_COMPLETED` | `identityhub.backup.runs{result=success}` | `SqliteBackupService.RunAsync` |
| `REFRESH_TOKEN_REUSE_DETECTED` | `identityhub.security.refresh_reuse_detected` | `RefreshTokenReuseProtector.ConfirmAsync`, depois da revogação auditada |
| `REFRESH_CSRF_REJECTED` | `identityhub.auth.refresh{result=csrf_rejected}` | `CookieCsrfGuard`, antes de ler o cookie |
| `CLEANUP_COMPLETED` | `identityhub.cleanup.runs`, `identityhub.cleanup.deleted` | `TokenCleanupHostedService.RunOnceAsync`, uma vez por execução |
| `CLEANUP_FAILED` | `identityhub.cleanup.runs{result=failure}` | `TokenCleanupHostedService.RunOnceAsync`, uma vez por execução |
| `EMAIL_DELIVERY_FAILED` | `identityhub.email.delivery_failures` | `EmailDispatchService`, uma vez por e-mail, depois da última tentativa. Novas tentativas não contam |
| `EMAIL_QUEUE_FULL` | `identityhub.email.queue_full` | `EmailQueue.Enqueue` |
| `LOGIN_UNKNOWN_ACCOUNT_AUDIT_SUPPRESSED` | `identityhub.auth.unknown_account_audit_suppressed` | `LoginCommandHandler`. A mensagem sai uma vez por conexão e janela; o contador soma cada evento omitido |
| `LOGIN_THROTTLE_CAPACITY_REACHED` | — | `LoginThrottleService`, no máximo uma vez por janela por instância |
| `LOGIN_AUDIT_COUNTER_FAILED` | — | `LoginCommandHandler`, quando o contador por conexão não pôde ser gravado. Só o tipo da exceção |

## Backup e restore

### O que salvar

| Item | Como |
|---|---|
| Banco de dados | Backup automático da API |
| Pasta das chaves OIDC, com `keys.json` | Cópia própria, cifrada e separada da cópia do banco |
| Pasta das chaves do Data Protection (`DataProtection:KeysPath`, padrão `keys/dataprotection`) | Cópia própria, cifrada e separada da cópia do banco |
| Segredos (`Jwt`, `Audit`, SMTP, IA, senha do certificado do Data Protection) | Cofre de segredos |
| Avatares (`Storage:AvatarsPath`) | Cópia da pasta |

**O backup do banco não substitui os outros.** Sem as chaves OIDC, os tokens já emitidos para os aplicativos deixam de valer. Sem as chaves do Data Protection, links de redefinição de senha e cookies do provedor OIDC deixam de valer após a restauração, e os códigos dos apps autenticadores deixam de ser aceitos (as chaves TOTP ficam cifradas com elas; só os códigos de recuperação funcionam). **Faça o backup do banco e das chaves do Data Protection juntos e restaure os dois juntos.** Sem a chave de integridade, atual e anteriores, a auditoria restaurada não pode ser verificada. Não guarde essas chaves junto do backup do banco: ele contém dados pessoais, hashes de senha e os segredos de 2FA.

### Configuração

| Chave | Padrão | Regra |
|---|---|---|
| `Backup:Enabled` | `false` | Liga o backup automático e o endpoint |
| `Backup:Path` | vazio | Obrigatória e com permissão de escrita quando ligado |
| `Backup:IntervalHours` | `24` | De 1 a 720 |
| `Backup:Retain` | `7` | De 1 a 1000 arquivos |

A cópia é feita com a API em uso, passa por `PRAGMA integrity_check` e só então recebe o nome final, `identityhub-<data e hora em UTC>.db`. Os mais antigos além de `Retain` são apagados. Envie os arquivos para outra máquina: um backup no mesmo disco não protege contra a perda dele.

`POST /api/admin/backups` gera um backup na hora (1 a cada 5 minutos por Admin) e conta na retenção. Não existe endpoint para baixar nem para restaurar.

### Verificar

```bash
sqlite3 <backup> "PRAGMA integrity_check; SELECT COUNT(*) FROM AspNetUsers;"
```

O resultado esperado é `ok` e o número de usuários.

### Restaurar

1. Pare a API.
2. Mova o banco atual e os arquivos `-wal` e `-shm`, se existirem, para outra pasta. Não os apague.
3. Copie o backup para o caminho de `ConnectionStrings:Default`, com permissão de escrita para a conta da API.
4. Confirme que as chaves de integridade em uso na data do backup estão configuradas.
5. Inicie a API e aguarde `/health/ready`.
6. Faça a [revogação total](#revogação-total): sessões encerradas depois do backup voltam a existir no banco restaurado.
7. Verifique a auditoria e refaça o que aconteceu depois do backup e ainda importa: contas desativadas, papéis removidos, senhas trocadas e chaves de API revogadas.

### Teste periódico

A cada três meses, e depois de mudar a infraestrutura, restaure o backup mais recente em um banco temporário, em outra máquina. Compare o número de usuários, execute a verificação da auditoria e apague a cópia. Anote quanto tempo levou: esse é o seu tempo real de recuperação.

## Retenção de tokens

A tarefa `TokenCleanupHostedService` remove periodicamente o que já não serve para autenticação. Configuração em `Cleanup` (padrão: ligada, a cada 24 horas):

| Chave | Padrão | O que controla |
|---|---|---|
| `Enabled` | `true` | Fora de Development, a API recusa iniciar com `false` |
| `IntervalHours` | `24` | Intervalo entre execuções |
| `RefreshTokenRetentionDays` | `30` | Remove refresh tokens cuja expiração **ou** revogação seja anterior a esse prazo. Tokens **ativos** nunca são removidos. O mesmo prazo limita por quanto tempo um token já trocado ainda é reconhecível na [detecção de reuso](authentication.md) |
| `OidcRetentionDays` | `14` | Limite passado ao `PruneAsync` do OpenIddict para tokens e autorizações |
| `BatchSize` | `1000` | Tamanho do lote de remoção de refresh tokens |

**Não é removido:** o log de auditoria (imutável) fica fora desta limpeza. IP e user agent dos refresh tokens são dados pessoais retidos só pelo prazo acima; depois da remoção, somem com a linha.

## Tabela de bloqueio de login

`LoginThrottles` guarda os contadores de [bloqueio de login](authentication.md#sign-in-blocking): uma linha por identificador e conexão com falhas recentes, e uma linha por conexão para o teto de auditoria de contas inexistentes. Só há hashes HMAC, nunca o identificador nem o IP.

| Chave (`Auth:LoginThrottle`) | Padrão | Para que serve |
|---|---|---|
| `UnknownAccountAuditLimit` | `5` (de 1 a 1000) | Quantas falhas com conta inexistente, por conexão e por `Window`, viram `LoginFailed` na auditoria. A seguinte grava um único `LoginBlocked` com `security.login_flood_detected`; as demais só contam em `identityhub.auth.unknown_account_audit_suppressed` |
| `MaxEntries` | `20000` (de 1000 a 10000000) | Teto de linhas da tabela. Acima dele, saem primeiro as linhas mais antigas sem bloqueio vigente; uma linha com bloqueio vigente nunca sai |

**Tamanho esperado.** Em uso normal, a tabela tem cerca de uma linha por par identificador e conexão com falha nos últimos 15 minutos, mais uma por conexão com falha. A limpeza oportunista (no máximo 200 linhas por minuto por instância) e a limpeza periódica removem o resto. Medido em 22/12/2026: 600 logins com e-mails aleatórios, cada um de um /64 diferente, criaram 1200 linhas (600 de identificador e 600 de conexão) e somaram cerca de 180 KB ao banco em relação às 600 linhas de antes desta mudança, ou seja, cerca de 0,3 KB por linha. No teto padrão, a tabela fica perto de 6 MB.

**Avisos.**

- `LOGIN_UNKNOWN_ACCOUNT_AUDIT_SUPPRESSED limit=… windowMinutes=…`: uma conexão passou do teto de auditoria. É esperado durante varreduras e ataques de dicionário. Não traz identificador, IP nem chave; o IP está no evento `security.login_flood_detected` da auditoria.
- `LOGIN_THROTTLE_CAPACITY_REACHED maxEntries=…`: todas as linhas têm bloqueio vigente e novas falhas deixaram de ser contadas até alguma vencer. O limite de requisições por conexão continua valendo. Se aparecer fora de um ataque, suba `MaxEntries`.

**Eventos antigos.** Eventos `LoginFailed`, `PasswordResetRequested` e `PasswordReset` gravados antes desta mudança continuam com o identificador como foi digitado: a cadeia HMAC da auditoria não permite reescrever nem apagar eventos. Em produção, eles ficam na trilha, que não tem limpeza. Em desenvolvimento, para começar sem eles, apague o arquivo SQLite (com `-wal` e `-shm`) e suba a API de novo: o banco é recriado vazio.

## Limitações conhecidas

- **Uma única instância.** A ordem da auditoria, os limites de requisições, o cache de sessões e o estado das verificações ficam na memória do processo. Ver [Retention and limitations](administration.md#retention-and-limitations).
- **SQLite.** Há um escritor por vez e o banco fica no disco da API. Serve bem a um volume moderado; para mais que isso, é preciso outro banco.
- **Métricas e traces só por envio OTLP.** Não há endpoint de scrape nem painéis prontos, e os logs não são exportados por OpenTelemetry. Ver [Observabilidade](#observabilidade).
- **Rotação de JWT e de integridade exige reinício.** Só as chaves OIDC são trocadas com a API em uso.
- **O intervalo entre dois backups pode ser perdido.** Não há réplica nem recuperação para um instante específico.
- **A fila de e-mails fica na memória.** No desligamento normal, a API tenta entregar o que falta por até 10 segundos. Se o processo morrer (falha, `kill -9`, falta de memória) ou o prazo acabar, os e-mails ainda na fila se perdem sem registro individual, e o usuário precisa pedir de novo (esqueci a senha ou reenviar confirmação).
