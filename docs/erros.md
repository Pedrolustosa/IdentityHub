# Erros da API

Toda resposta de erro da API é um `ProblemDetails` (`application/problem+json`) com `status`, `title`, `code` e `correlationId`. `detail` aparece quando há uma mensagem para a pessoa; `errors` aparece nas validações de modelo. Nenhum corpo traz texto de exceção, pilha, segredo ou o identificador digitado.

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found",
  "status": 404,
  "detail": "User not found.",
  "code": "user_not_found",
  "correlationId": "4b1f0c7e-9a52-4d2e-8f0a-2f6f4f1c3a77",
  "traceId": "00-…"
}
```

O cliente decide o texto pela `code`; o `status` serve de reserva. O `correlationId` também vem no cabeçalho `X-Correlation-Id` e é o que o suporte usa para achar a requisição nos logs.

## Como a garantia funciona

- **Compilador**: `Result.Failure` e `Result<T>.Failure` exigem `code`. Um erro novo sem código não compila.
- **Catálogo único**: todos os códigos ficam em `ErrorCodes` (`IdentityHub.Application/Common/ErrorCodes.cs`). Não há código solto em string.
- **Erros fora do `Result`**: respostas sem corpo (autenticação, autorização, rota inexistente, método, tamanho, tipo de conteúdo, `500`) recebem um `ProblemDetails` por `UseStatusCodePages`, e `AddCorrelatedProblemDetails` preenche `code` pelo status quando ninguém o definiu (tabela [Códigos por status](#códigos-por-status)). Quem já define `code` não é sobrescrito.
- **Testes**: `ErrorContractTests` verifica que os códigos são snake_case, únicos, com até 64 caracteres e usados no código; que esta tabela e o catálogo têm exatamente os mesmos códigos; que todo `ErrorKind` vira `status`, `code` e `correlationId`; e caminhos reais (`401`, `403`, `404`, `400`, `409`, `503`). O teste do cliente `error-codes.spec.ts` lê esta tabela e confere a coluna **Tela** com o mapa do cliente e os arquivos `pt.json` e `en.json`. O E2E `error-contract.spec.ts` confere a resposta pela rede.

## Regras

- **Estabilidade**: um código publicado não muda de nome nem de significado. Um significado novo ganha um código novo; um código que deixou de ser usado sai do catálogo e desta tabela no mesmo PR, e a chave do cliente pode ficar para eventos antigos.
- **Formato**: snake_case, até 64 caracteres, só `a-z`, `0-9` e `_`.
- **Reuso**: o mesmo significado usa o mesmo código em qualquer rota (por exemplo, `user_not_found`).
- **Sem oráculo em fluxo anônimo**: o código não pode revelar se uma conta existe. Login com e-mail inexistente e com senha errada respondem `invalid_credentials`; um identificador bloqueado responde `login_temporarily_blocked` com ou sem conta; redefinição de senha com e-mail inexistente e com token inválido respondem `invalid_reset_token`; cadastro com confirmação de e-mail responde `202` igual para e-mail novo e repetido. Só o cadastro aberto sem confirmação responde `409` `registration_conflict`, porque nesse modo a conta é criada na hora (ver [Account enumeration](authentication.md#account-enumeration)).
- **Mensagens**: `detail` é texto em inglês para quem integra; a tela usa a chave de tradução.

## Coluna Tela

- Uma chave (por exemplo `errors.codes.user_not_found`) é o texto que o cliente mostra, em português e inglês.
- `—` quer dizer que o cliente não tem chave para o código: em `400` mostra o `detail` ou os `errors` do servidor (regras de senha do Identity, limites com números), e nos demais casos o código não chega à tela (API, CLI ou tratado pelo interceptor).
- `429` passa antes pelo tratamento de espera: `login_temporarily_blocked` mostra os minutos e `rate_limited` mostra os segundos de `Retry-After`.

## Catálogo

| Código | Status | Quando acontece | Tela |
|---|---|---|---|
| `invalid_request` | 400 | Validação de modelo ou JSON inválido sem código próprio | — |
| `authentication_required` | 401 | Sem token, token malformado, assinatura inválida, token expirado ou chave de API inválida | `errors.unauthorized` |
| `permission_denied` | 403 | Autenticado, mas sem a permissão exigida pela rota | `errors.forbidden` |
| `not_found` | 404 | Rota inexistente | `errors.notFound` |
| `method_not_allowed` | 405 | Método HTTP não aceito pela rota | `errors.generic` |
| `request_too_large` | 413 | Corpo acima do limite da rota | `errors.codes.request_too_large` |
| `unsupported_media_type` | 415 | `Content-Type` não aceito | `errors.generic` |
| `internal_error` | 500 | Erro inesperado no servidor; o corpo não traz detalhes | `errors.generic` |
| `rate_limited` | 429 | Limite de requisições da política atingido | `errors.rateLimited` |
| `invalid_credentials` | 401 | Login com e-mail inexistente ou senha errada | `errors.unauthorized` |
| `login_temporarily_blocked` | 429 | Muitas falhas de login ou de segredo para o identificador ou a conexão | `errors.loginTemporarilyBlocked` |
| `account_deactivated` | 403 | Login de conta desativada | `errors.codes.account_deactivated` |
| `email_not_confirmed` | 403 | Login com senha certa e e-mail não confirmado | `errors.emailNotConfirmed` |
| `invalid_two_factor_code` | 401 | Código TOTP ou de recuperação errado, ou código TOTP já usado | `errors.codes.invalid_two_factor_code` |
| `invalid_challenge` | 401 | Desafio de 2FA expirado ou inválido, ou conta alterada (senha, status, perfis ou 2FA) depois da primeira etapa | `errors.codes.invalid_challenge` |
| `registration_closed` | 403 | Cadastro público desligado | `errors.registrationClosed` |
| `role_not_allowed` | 403 | Cadastro pedindo um perfil fora da lista permitida | `errors.roleNotAllowed` |
| `registration_conflict` | 409 | Cadastro aberto sem confirmação com e-mail já usado | `errors.conflict` |
| `invalid_email` | 400 | E-mail recusado pelo Identity ao criar a conta | — |
| `invalid_confirmation_token` | 400 | Link de confirmação de e-mail inválido ou expirado | `errors.codes.invalid_confirmation_token` |
| `invalid_reset_token` | 400 | Redefinição de senha com token inválido, expirado ou e-mail inexistente | `errors.codes.invalid_reset_token` |
| `invalid_password` | 400 | Senha atual errada ao trocar a senha ou ao confirmar uma operação sensível | `errors.codes.invalid_password` |
| `password_policy` | 400 | Senha nova recusada pelas regras de senha | — |
| `password_unchanged` | 400 | Senha nova igual à atual | `errors.codes.password_unchanged` |
| `concurrent_update` | 409 | A conta foi alterada por outra operação durante a troca de senha; nada foi gravado e basta tentar de novo | `errors.codes.concurrent_update` |
| `password_change_required` | 403 | Conta precisa trocar a senha antes de usar outras rotas | `errors.passwordChangeRequired` |
| `refresh_token_missing` | 401 | Renovação sem o cookie de refresh | `errors.unauthorized` |
| `invalid_refresh_token` | 401 | Refresh token desconhecido, revogado ou expirado | `errors.unauthorized` |
| `refresh_token_reused` | 401 | Refresh token já usado fora da janela de tolerância; a sessão é revogada | `errors.sessionCompromised` |
| `csrf_rejected` | 403 | Rota de cookie sem o cabeçalho do cliente ou com origem não aceita | `errors.csrfRejected` |
| `session_revoked` | 401 | Token de uma sessão encerrada ou de usuário desativado | `errors.sessionRevoked` |
| `token_outdated` | 401 | Token emitido antes de uma mudança de senha, 2FA ou perfis | `errors.unauthorized` |
| `session_validation_unavailable` | 503 | Não foi possível ler o estado da sessão | `errors.sessionValidationUnavailable` |
| `session_not_identified` | 401 | Token sem a sessão (`sid`) exigida pela operação | `errors.unauthorized` |
| `session_not_found` | 404 | Sessão a encerrar não existe ou é de outro usuário | `errors.notFound` |
| `session_not_allowed` | 403 | Conta inativa ou bloqueada, ou token sem versão ou sem sessão, ao abrir a sessão do provedor OIDC | `errors.forbidden` |
| `two_factor_already_enabled` | 409 | Configurar ou ativar 2FA que já está ativo | `errors.codes.two_factor_already_enabled` |
| `two_factor_not_enabled` | 409 | Desativar 2FA, gerar códigos de recuperação ou redefinir o 2FA de outro usuário sem 2FA ativo | `errors.codes.two_factor_not_enabled` |
| `cannot_reset_own_two_factor` | 409 | Redefinir o próprio 2FA pela gestão de usuários (use o perfil) | `errors.codes.cannot_reset_own_two_factor` |
| `user_not_found` | 404 | Usuário inexistente | `errors.codes.user_not_found` |
| `user_already_exists` | 409 | Criar pela gestão de usuários uma conta com e-mail já usado | `errors.codes.user_already_exists` |
| `account_update_rejected` | 400 | Atualização de conta ou perfil recusada pelo Identity | — |
| `self_deactivation` | 409 | Admin tentando desativar a própria conta | `errors.codes.self_deactivation` |
| `self_role_removal` | 409 | Admin tentando remover o próprio perfil Admin | `errors.codes.self_role_removal` |
| `last_admin` | 409 | Operação deixaria o sistema sem Admin ativo | `errors.codes.last_admin` |
| `admin_account_restricted` | 403 | Quem não é Admin tentando alterar uma conta Admin | `errors.adminAccountRestricted` |
| `privilege_escalation` | 403 | Conceder um perfil com permissões que quem concede não tem | `errors.privilegeEscalation` |
| `public_role_restricted` | 403 | Alterar um perfil de cadastro público sem ser Admin | `errors.codes.public_role_restricted` |
| `invalid_role` | 400 | Filtro de perfil inválido na lista de usuários | `errors.invalidRole` |
| `role_not_found` | 400, 404 | Perfil inexistente (400 ao criar uma conta) | `errors.codes.role_not_found` |
| `role_name_in_use` | 400, 409 | Nome de perfil já usado | `errors.codes.role_name_in_use` |
| `invalid_role_name` | 400 | Nome de perfil recusado pelo Identity | — |
| `role_assignment_rejected` | 400 | Atribuição ou remoção de perfil recusada pelo Identity | — |
| `role_update_rejected` | 400 | Criação, alteração ou exclusão de perfil recusada pelo Identity | — |
| `role_already_assigned` | 409 | Pedido de acesso a um perfil que o usuário já tem | `errors.codes.role_already_assigned` |
| `role_in_use` | 409 | Excluir perfil atribuído a usuários | `errors.codes.role_in_use` |
| `system_role_protected` | 409 | Alterar ou excluir perfil do sistema | `errors.codes.system_role_protected` |
| `admin_role_locked` | 409 | Alterar as permissões do perfil Admin | `errors.codes.admin_role_locked` |
| `admin_role_restricted` | 403, 409 | Atribuir ou remover o perfil Admin por um caminho não permitido (409); criar uma conta com o perfil Admin sem ser Admin (403) | `errors.codes.admin_role_restricted` |
| `would_lock_out` | 409 | Mudança de permissões tiraria de todos a gestão de perfis | `errors.codes.would_lock_out` |
| `unknown_permission` | 400 | Permissão fora do catálogo | `errors.codes.unknown_permission` |
| `invalid_max_grant_hours` | 400 | Duração máxima de acesso temporário fora do intervalo | — |
| `role_not_requestable` | 400, 409 | Perfil que não aceita pedido de acesso | `errors.codes.role_not_requestable` |
| `request_already_open` | 409 | Já existe pedido aberto para o mesmo perfil | `errors.codes.request_already_open` |
| `too_many_pending` | 409 | Limite de pedidos pendentes atingido | `errors.codes.too_many_pending` |
| `request_not_pending` | 409 | Aprovar, negar ou revogar um pedido que não está no estado esperado | `errors.codes.request_not_pending` |
| `self_review` | 409 | Revisar o próprio pedido de acesso | `errors.codes.self_review` |
| `access_request_not_found` | 404 | Pedido de acesso inexistente | `errors.notFound` |
| `invalid_grant_hours` | 400 | Duração pedida ou concedida fora do intervalo | — |
| `invalid_reason_length` | 400 | Justificativa do pedido fora do tamanho | — |
| `invalid_note_length` | 400 | Nota da negativa fora do tamanho | — |
| `invalid_page` | 400 | Página ou tamanho de página fora do intervalo | — |
| `simulation_too_broad` | 400 | Simulação com mudanças demais | `errors.codes.simulation_too_broad` |
| `invalid_simulation_changes` | 400 | Simulação sem mudanças ou com mudanças em excesso | — |
| `unknown_change_type` | 400 | Tipo de mudança desconhecido na simulação | — |
| `invalid_explain_request` | 400 | Pedido de explicação de acesso incompleto | — |
| `ai_disabled` | 503 | Assistente de IA não configurado | `errors.codes.ai_disabled` |
| `ai_unavailable` | 502 | Provedor de IA não respondeu ou respondeu com erro | `errors.codes.ai_unavailable` |
| `api_key_limit_reached` | 409 | Limite de chaves de API ativas do usuário | `errors.codes.api_key_limit_reached` |
| `api_key_name_in_use` | 409 | Nome de chave de API já usado | `errors.codes.api_key_name_in_use` |
| `api_key_read_only` | 403 | Chave de API somente leitura em rota de escrita | `errors.codes.api_key_read_only` |
| `api_key_not_found` | 404 | Chave de API inexistente ou de outro usuário | `errors.notFound` |
| `invalid_api_key_name` | 400 | Nome de chave de API vazio ou longo demais | — |
| `invalid_api_key_expiration` | 400 | Validade da chave de API fora do intervalo | — |
| `invalid_api_key_scope` | 400 | Escopo de chave de API desconhecido | — |
| `avatar_too_large` | 400 | Imagem de perfil acima do tamanho | `errors.codes.avatar_too_large` |
| `avatar_invalid_type` | 400 | Arquivo que não é uma imagem aceita | `errors.codes.avatar_invalid_type` |
| `avatar_empty` | 400 | Envio de imagem sem arquivo | `errors.codes.avatar_empty` |
| `avatar_not_found` | 404 | Usuário sem foto de perfil | `errors.notFound` |
| `avatar_storage_unavailable` | 503 | Não foi possível gravar a imagem | `errors.generic` |
| `oidc_invalid_request` | 400 | Pedido de autorização OIDC inválido | `errors.codes.oidc_invalid_request` |
| `oidc_client_not_found` | 404 | Aplicação OIDC inexistente | `errors.codes.oidc_client_not_found` |
| `oidc_authorization_not_found` | 404 | Autorização OIDC inexistente ou de outro usuário | `errors.notFound` |
| `client_id_in_use` | 409 | `client_id` de aplicação OIDC já usado | `errors.codes.client_id_in_use` |
| `invalid_redirect_uri` | 400 | URI de redirecionamento recusada | `errors.codes.invalid_redirect_uri` |
| `invalid_scope` | 400 | Escopo OIDC desconhecido ou não permitido | `errors.codes.invalid_scope` |
| `invalid_display_name` | 400 | Nome de exibição da aplicação OIDC vazio ou longo demais | — |
| `public_client_without_secret` | 400 | Girar o segredo de uma aplicação OIDC pública | — |
| `invalid_dashboard_period` | 400 | Período do painel fora dos valores aceitos | — |
| `audit_unavailable` | 503 | A auditoria não gravou; a operação crítica foi desfeita | `errors.auditUnavailable` |
| `backup_disabled` | 409 | Backup desligado na configuração | — |
| `backup_in_progress` | 409 | Já existe um backup em andamento | — |
| `backup_failed` | 503 | O backup não terminou | — |

## Códigos por status

Quando a resposta de erro não traz `code` próprio, o código vem do status:

| Status | Código |
|---|---|
| `401` | `authentication_required` |
| `403` | `permission_denied` |
| `404` | `not_found` |
| `405` | `method_not_allowed` |
| `413` | `request_too_large` |
| `415` | `unsupported_media_type` |
| `429` | `rate_limited` |
| `5xx` | `internal_error` |
| outro `4xx` | `invalid_request` |

## Erros gerados pelo proxy do compose

No [Docker](deployment.md#docker), o nginx fica na frente da API e responde sozinho quando a requisição não chega a ela. Esses erros têm o mesmo formato, com `status`, `title`, `detail` e `code`, mas **sem** `correlationId`: a API não os viu. Os erros que a própria API devolve passam pelo nginx sem mudança.

| Status | Código | Quando acontece | Tela |
|---|---|---|---|
| `413` | `request_too_large` | Corpo acima de 2 MB mais 64 KB, o mesmo limite do envio de avatar | `errors.codes.request_too_large` |
| `502`, `503`, `504` | `upstream_unavailable` | A API está parada, reiniciando ou não respondeu a tempo | `errors.codes.upstream_unavailable` |

`request_too_large` é o mesmo código que a API usa para `413`. `upstream_unavailable` só existe no proxy e fica fora de `ErrorCodes`. Nenhum dos dois encerra a sessão no cliente.

## Fora deste contrato

- Os endpoints do protocolo OpenID Connect (`/connect/*`, `/.well-known/*`) respondem no formato OAuth 2.0 (`error`, `error_description`) do OpenIddict, como a especificação exige.
- Os endpoints de saúde (`/health/*`) respondem no formato próprio do health check.
