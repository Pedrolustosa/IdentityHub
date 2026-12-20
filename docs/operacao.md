# Operação

[← Voltar ao README](../README.md)

Runbook para quem mantém o IdentityHub em produção: deploy, rotação de chaves, incidentes, monitoramento e backup.

- [Ambientes e configuração](#ambientes-e-configuração)
- [Deploy](#deploy)
- [Rollback](#rollback)
- [Rotação planejada](#rotação-planejada)
- [Incidentes](#incidentes)
- [Monitoramento](#monitoramento)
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

1. Confirme que o [CI](../.github/workflows/ci.yml) passou no commit. Cada push em `master` publica os artefatos `identityhub-api` e `identityhub-client`, guardados por 7 dias. Guarde em outro lugar os da versão que está em produção: eles são usados no rollback.
2. Gere um backup e anote o nome do arquivo retornado:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/admin/backups
   ```

3. Pare a API. Só pode haver uma instância usando o banco.
4. Substitua a pasta publicada pelo artefato novo. O banco, as chaves OIDC, as chaves do Data Protection, os avatares e os backups devem ficar fora dela. Cookies `IdentityHub.Idp` emitidos antes da claim `tv` deixam de valer: cada usuário entra de novo uma vez.
5. Inicie a API. As migrations pendentes são aplicadas na inicialização, pelo `DatabaseInitializer`.
6. Aguarde `GET <api>/health/ready` responder `200`. Se o status for `Degraded`, consulte os detalhes em `GET <api>/api/admin/health`.
7. Publique o cliente (o mesmo artefato `identityhub-client` do CI) e ajuste só o `config.json` do ambiente:
   - `{ "apiUrl": "" }` atrás de um proxy reverso na mesma origem (veja [Deployment](deployment.md#client-runtime-configuration));
   - ou `{ "apiUrl": "https://<api-do-ambiente>" }` com CORS na API apontando para a origem exata do cliente.
   Garanta `Cache-Control: no-store` em `config.json` (e em `index.html`). Não é necessário rebuild para promover o artefato entre ambientes.
8. Faça login.

> [!IMPORTANT]
> A migration `HashRefreshTokens` revoga todos os refresh tokens e incrementa o `TokenVersion` de todos os usuários. **Todas as sessões terminam** e os access tokens em circulação passam a ser rejeitados; todo mundo precisa entrar de novo. Backups do banco feitos **antes** dessa migration ainda contêm refresh tokens em texto puro (já revogados no banco novo). Proteja ou descarte esses backups conforme a política de retenção.

## Rollback

1. Pare a API.
2. Se o deploy aplicou alguma migration, [restaure o backup](#restaurar) feito antes dele. As migrations não são desfeitas automaticamente, e a versão anterior não conhece o banco novo. O que foi gravado depois do backup se perde.
3. Se não houve migration, mantenha o banco.
4. Publique os artefatos da versão anterior, da API e do cliente.
5. Inicie a API e confira `/health/ready`.

Para saber se houve migration, compare a pasta `IdentityHubServer/src/IdentityHub.Infrastructure/Persistence/Migrations` das duas versões.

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

Com `keepCurrentSession` em `true`, só a sua sessão da API continua. A operação também incrementa o `TokenVersion` de todos, encerra o cookie do provedor OIDC (`IdentityHub.Idp`) na próxima validação e revoga tokens e autorizações OpenIddict já emitidos aos aplicativos. Access tokens JWT dos aplicativos continuam válidos até expirarem (padrão `Oidc:AccessTokenLifetimeMinutes` = 15), a menos que o aplicativo use introspecção. Chaves de API não são afetadas.

### Sessão do provedor OIDC e tokens dos aplicativos

O cookie `IdentityHub.Idp` guarda o identificador do usuário, a hora do login e a claim `tv` (versão do token). Em cada uso (autorização, consentimento, logout), a validação central confere se a conta está ativa e se `tv` ainda é a versão atual. Cookies antigos sem `tv` são rejeitados uma vez após o deploy desta regra.

| Evento | Sessão da API | Cookie `IdentityHub.Idp` | Tokens / autorizações dos apps OIDC |
|---|---|---|---|
| Troca ou redefinição de senha | Encerrada | Rejeitado (`tv`) | Revogados por sujeito |
| Desativação do usuário | Encerrada | Rejeitado (`tv` + inativo) | Revogados por sujeito |
| Revogação total de emergência | Encerrada (exceto a atual se pedida) | Rejeitado (`tv`) | Revogados para todos |
| Mudança de perfil / permissões / 2FA | Access token da API fica desatualizado | Rejeitado (`tv`) | **Não** revogados |
| Logout no cliente | Encerrada | Apagado (`DELETE /api/oidc/session`) | Autorizações do app permanecem até o app pedir logout |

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
| `AUDIT_VERIFICATION_FAILED` | Error | A verificação periódica não conseguiu rodar |
| `BACKUP_FAILED` | Error | Verificar espaço e permissão em `Backup:Path`. Nova tentativa em 1 hora |
| `BACKUP_DISABLED` | Warning | Aparece na inicialização, fora de Development, quando o backup está desligado |
| `OIDC_KEY_MAINTENANCE_FAILED` | Error | A rotação ou a remoção diária de chaves OIDC falhou |
| `OIDC_KEY_FILE_NOT_REMOVED` | Warning | Uma chave fora de uso ficou no disco. Apagar o arquivo à mão |
| `SESSION_VALIDATION_FAILED` | Error | O estado das sessões não pôde ser lido; as requisições recebem `503` |
| `REFRESH_TOKEN_REUSE_DETECTED` | Warning | Reuso de refresh token fora da tolerância. Verificar a sessão na auditoria, contatar o usuário e considerar [revogação total](#revogação-total) se o alcance for incerto |
| `CLEANUP_FAILED` | Error | A limpeza periódica de tokens falhou. Verificar disco, banco e logs; a API continua no ar |
| `EMAIL_DELIVERY_FAILED` | Error | Um e-mail falhou depois de 4 tentativas (espera de 1, 5 e 30 s). A mensagem traz o tipo, o destinatário mascarado e o tipo da exceção. Verificar o servidor SMTP, a credencial e `Email:Smtp:SecurityMode`. O usuário precisa pedir de novo |
| `EMAIL_QUEUE_FULL` | Error | A fila de e-mails (1000 mensagens) está cheia e a mensagem foi descartada; a resposta HTTP não muda. Indica SMTP lento ou fora do ar, ou um volume anormal de pedidos |
| `EMAIL_QUEUE_CLOSED` | Warning | Um e-mail foi pedido durante o desligamento da API e não foi enfileirado |
| `REGISTRATION_ENUMERATION_OPEN` | Warning | Aparece na inicialização, fora de Development, com SMTP configurado e `Registration:RequireEmailConfirmation = false`: o cadastro revela se um e-mail já tem conta. Risco aceito enquanto a opção estiver desligada |
| `SMTP_SECURITY_MODE_PORT_MISMATCH` | Warning | Aparece na inicialização, fora de Development: `StartTls` com a porta 465, ou `SslOnConnect` com 587 ou 25. Conferir a porta e o modo |

`BACKUP_COMPLETED` (Information) confirma cada backup. Um dia sem essa mensagem também merece um alerta. `CLEANUP_COMPLETED` (Information) confirma cada limpeza (quantidades e duração). Um intervalo sem essa mensagem, com `Cleanup:Enabled`, degrada o `ready`.

Acompanhe ainda:

- **Picos de `429`** em `HTTP_REQUEST`: força bruta, um cliente em loop ou um proxy fora de `KnownProxies`, que faz todos os usuários dividirem o mesmo limite.
- **Limites por prefixo IPv6.** Clientes IPv6 são contados pelo prefixo de `RateLimiting:Ipv6PrefixLength` bits (padrão `/64`, aceito de `48` a `128`); IPv4, pelo endereço inteiro. Um `/64` costuma ser uma única casa ou servidor, que pode trocar de endereço à vontade dentro dele, por isso conta como um cliente só. O custo: usuários atrás do mesmo `/64` (uma rede corporativa ou de operadora que distribui endereços de um só prefixo) dividem o limite. Se isso causar `429` legítimos, aumente o prefixo (por exemplo `/96`) ou os limites; reduzir para `/56` ou `/48` aperta o cerco a quem tem um bloco maior, à custa de mais usuários dividindo o mesmo limite.
- **Picos de `401`** e de `ACCESS_TOKEN_REJECTED` com `session_revoked`: esperados depois de uma revogação; fora disso, podem ser tokens copiados em uso.

### Correlação de logs

Fora de Development, cada linha de log é um JSON, com horário em UTC. Toda requisição gera uma linha `HTTP_REQUEST` com método, rota, status, duração e `correlationId`. A URL, a query string, os cabeçalhos e o corpo nunca são registrados.

- O cliente envia um `X-Correlation-Id` por requisição, e a API o devolve no cabeçalho da resposta e em `correlationId` nos erros. Um valor ausente ou inválido é substituído.
- Em um erro do servidor, o usuário vê um **código de suporte**. Esse é o `correlationId`.
- Busque por ele para ver todas as linhas daquela requisição. Nos escopos há também `TraceId`, `UserId` e `SessionId` (os 8 primeiros caracteres).

## Backup e restore

### O que salvar

| Item | Como |
|---|---|
| Banco de dados | Backup automático da API |
| Pasta das chaves OIDC, com `keys.json` | Cópia própria, cifrada e separada da cópia do banco |
| Pasta das chaves do Data Protection (`DataProtection:KeysPath`, padrão `keys/dataprotection`) | Cópia própria, cifrada e separada da cópia do banco |
| Segredos (`Jwt`, `Audit`, SMTP, IA, senha do certificado do Data Protection) | Cofre de segredos |
| Avatares (`Storage:AvatarsPath`) | Cópia da pasta |

**O backup do banco não substitui os outros.** Sem as chaves OIDC, os tokens já emitidos para os aplicativos deixam de valer. Sem as chaves do Data Protection, links de redefinição de senha e cookies do provedor OIDC deixam de valer após a restauração. Sem a chave de integridade, atual e anteriores, a auditoria restaurada não pode ser verificada. Não guarde essas chaves junto do backup do banco: ele contém dados pessoais, hashes de senha e os segredos de 2FA.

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

## Limitações conhecidas

- **Uma única instância.** A ordem da auditoria, os limites de requisições, o cache de sessões e o estado das verificações ficam na memória do processo. Ver [Retention and limitations](administration.md#retention-and-limitations).
- **SQLite.** Há um escritor por vez e o banco fica no disco da API. Serve bem a um volume moderado; para mais que isso, é preciso outro banco.
- **Sem métricas exportáveis.** O acompanhamento é feito por logs e health checks. OpenTelemetry pode ser adotado no futuro.
- **Rotação de JWT e de integridade exige reinício.** Só as chaves OIDC são trocadas com a API em uso.
- **O intervalo entre dois backups pode ser perdido.** Não há réplica nem recuperação para um instante específico.
- **A fila de e-mails fica na memória.** No desligamento normal, a API tenta entregar o que falta por até 10 segundos. Se o processo morrer (falha, `kill -9`, falta de memória) ou o prazo acabar, os e-mails ainda na fila se perdem sem registro individual, e o usuário precisa pedir de novo (esqueci a senha ou reenviar confirmação).
