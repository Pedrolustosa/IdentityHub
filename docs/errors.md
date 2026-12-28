# API errors

Every API error response is a `ProblemDetails` (`application/problem+json`) with `status`, `title`, `code` and `correlationId`. `detail` appears when there is a message for the person; `errors` appears in model validation. No body carries exception text, a stack trace, a secret or the identifier that was typed.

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

The client chooses the text from `code`; `status` is the fallback. The `correlationId` also comes in the `X-Correlation-Id` header, and support uses it to find the request in the logs.

## How the guarantee works

- **Compiler**: `Result.Failure` and `Result<T>.Failure` require a `code`. A new error without a code does not compile.
- **Single catalog**: every code is in `ErrorCodes` (`IdentityHub.Application/Common/ErrorCodes.cs`). No code is a loose string.
- **Errors outside `Result`**: responses without a body (authentication, authorization, unknown route, method, size, content type, `500`) get a `ProblemDetails` from `UseStatusCodePages`, and `AddCorrelatedProblemDetails` fills in `code` from the status when nothing else set it (see [Codes by status](#codes-by-status)). A `code` that is already set is not overwritten.
- **Tests**: `ErrorContractTests` checks that the codes are snake_case, unique, up to 64 characters long and used in the code; that this table and the catalog have exactly the same codes; that every `ErrorKind` becomes a `status`, a `code` and a `correlationId`; and real paths (`401`, `403`, `404`, `400`, `409`, `503`). The client test `error-codes.spec.ts` reads this table and compares the **Screen** column with the client's map and the `pt.json` and `en.json` files. The E2E test `error-contract.spec.ts` checks the response over the network.

## Rules

- **Stability**: a published code never changes its name or meaning. A new meaning gets a new code; a code that is no longer used leaves the catalog and this table in the same PR, and its client key may stay for old events.
- **Format**: snake_case, up to 64 characters, only `a-z`, `0-9` and `_`.
- **Reuse**: the same meaning uses the same code on every route (for example, `user_not_found`).
- **No oracle in anonymous flows**: the code must not reveal whether an account exists. Signing in with an unknown email and with a wrong password both answer `invalid_credentials`; a blocked identifier answers `login_temporarily_blocked` with or without an account; resetting a password with an unknown email and with an invalid token both answer `invalid_reset_token`; registration with email confirmation answers the same `202` for a new and a repeated email. Only open registration without confirmation answers `409` `registration_conflict`, because in that mode the account is created right away (see [Account enumeration](authentication.md#account-enumeration)).
- **Messages**: `detail` is English text for integrators; the screen uses the translation key.

## The Screen column

- A key (for example `errors.codes.user_not_found`) is the text the client shows, in Portuguese and English.
- `—` means the client has no key for the code: on `400` it shows the server's `detail` or `errors` (Identity password rules, limits with numbers), and in the other cases the code never reaches the screen (API, CLI or handled by the interceptor).
- `429` goes through the wait handling first: `login_temporarily_blocked` shows the minutes and `rate_limited` shows the seconds from `Retry-After`.

## Catalog

| Code | Status | When it happens | Screen |
|---|---|---|---|
| `invalid_request` | 400 | Model validation or invalid JSON without a code of its own | — |
| `authentication_required` | 401 | No token, malformed token, invalid signature, expired token or invalid API key | `errors.unauthorized` |
| `permission_denied` | 403 | Authenticated, but without the permission the route requires | `errors.forbidden` |
| `not_found` | 404 | Unknown route | `errors.notFound` |
| `method_not_allowed` | 405 | HTTP method not accepted by the route | `errors.generic` |
| `request_too_large` | 413 | Body above the route's limit | `errors.codes.request_too_large` |
| `unsupported_media_type` | 415 | `Content-Type` not accepted | `errors.generic` |
| `internal_error` | 500 | Unexpected server error; the body has no details | `errors.generic` |
| `rate_limited` | 429 | The policy's request limit was reached | `errors.rateLimited` |
| `invalid_credentials` | 401 | Sign-in with an unknown email or a wrong password | `errors.unauthorized` |
| `login_temporarily_blocked` | 429 | Too many sign-in or secret failures for the identifier or the connection | `errors.loginTemporarilyBlocked` |
| `account_deactivated` | 403 | Sign-in to a deactivated account | `errors.codes.account_deactivated` |
| `email_not_confirmed` | 403 | Sign-in with the right password and an unconfirmed email | `errors.emailNotConfirmed` |
| `invalid_two_factor_code` | 401 | Wrong TOTP or recovery code, or a TOTP code that was already used | `errors.codes.invalid_two_factor_code` |
| `invalid_challenge` | 401 | Expired or invalid 2FA challenge, or an account changed (password, status, roles or 2FA) after the first step | `errors.codes.invalid_challenge` |
| `registration_closed` | 403 | Public registration is off | `errors.registrationClosed` |
| `role_not_allowed` | 403 | Registration asking for a role outside the allowed list | `errors.roleNotAllowed` |
| `registration_conflict` | 409 | Open registration without confirmation, with an email already in use | `errors.conflict` |
| `invalid_email` | 400 | Email refused by Identity when creating the account | — |
| `invalid_confirmation_token` | 400 | Invalid or expired email confirmation link | `errors.codes.invalid_confirmation_token` |
| `invalid_reset_token` | 400 | Password reset with an invalid or expired token, or an unknown email | `errors.codes.invalid_reset_token` |
| `invalid_password` | 400 | Wrong current password when changing the password or confirming a sensitive operation | `errors.codes.invalid_password` |
| `password_policy` | 400 | New password refused by the password rules | — |
| `password_unchanged` | 400 | New password equal to the current one | `errors.codes.password_unchanged` |
| `concurrent_update` | 409 | Another operation changed the account during the password change; nothing was saved, and trying again is enough | `errors.codes.concurrent_update` |
| `password_change_required` | 403 | The account must change its password before using other routes | `errors.passwordChangeRequired` |
| `refresh_token_missing` | 401 | Refresh without the refresh cookie | `errors.unauthorized` |
| `invalid_refresh_token` | 401 | Unknown, revoked or expired refresh token | `errors.unauthorized` |
| `refresh_token_reused` | 401 | Refresh token already used, outside the grace window; the session is revoked | `errors.sessionCompromised` |
| `csrf_rejected` | 403 | Cookie route without the client header or from an origin that is not accepted | `errors.csrfRejected` |
| `session_revoked` | 401 | Token of an ended session or of a deactivated user | `errors.sessionRevoked` |
| `token_outdated` | 401 | Token issued before a change of password, 2FA or roles | `errors.unauthorized` |
| `session_validation_unavailable` | 503 | The session state could not be read | `errors.sessionValidationUnavailable` |
| `session_not_identified` | 401 | Token without the session (`sid`) the operation requires | `errors.unauthorized` |
| `session_not_found` | 404 | The session to end does not exist or belongs to another user | `errors.notFound` |
| `session_not_allowed` | 403 | Inactive or locked account, or a token without a version or a session, when opening the OIDC provider session | `errors.forbidden` |
| `two_factor_already_enabled` | 409 | Setting up or enabling 2FA that is already on | `errors.codes.two_factor_already_enabled` |
| `two_factor_not_enabled` | 409 | Disabling 2FA, generating recovery codes or resetting another user's 2FA when it is not on | `errors.codes.two_factor_not_enabled` |
| `cannot_reset_own_two_factor` | 409 | Resetting your own 2FA from user management (use the profile) | `errors.codes.cannot_reset_own_two_factor` |
| `user_not_found` | 404 | Unknown user | `errors.codes.user_not_found` |
| `user_already_exists` | 409 | Creating an account from user management with an email already in use | `errors.codes.user_already_exists` |
| `account_update_rejected` | 400 | Account or profile update refused by Identity | — |
| `self_deactivation` | 409 | An Admin trying to deactivate their own account | `errors.codes.self_deactivation` |
| `self_role_removal` | 409 | An Admin trying to remove their own Admin role | `errors.codes.self_role_removal` |
| `last_admin` | 409 | The operation would leave the system without an active Admin | `errors.codes.last_admin` |
| `admin_account_restricted` | 403 | Someone who is not an Admin trying to change an Admin account | `errors.adminAccountRestricted` |
| `privilege_escalation` | 403 | Granting a role with permissions the person granting it does not have | `errors.privilegeEscalation` |
| `public_role_restricted` | 403 | Changing a public registration role without being an Admin | `errors.codes.public_role_restricted` |
| `invalid_role` | 400 | Invalid role filter in the user list | `errors.invalidRole` |
| `role_not_found` | 400, 404 | Unknown role (400 when creating an account) | `errors.codes.role_not_found` |
| `role_name_in_use` | 400, 409 | Role name already in use | `errors.codes.role_name_in_use` |
| `invalid_role_name` | 400 | Role name refused by Identity | — |
| `role_assignment_rejected` | 400 | Assigning or removing a role was refused by Identity | — |
| `role_update_rejected` | 400 | Creating, changing or deleting a role was refused by Identity | — |
| `role_already_assigned` | 409 | Access request for a role the user already has | `errors.codes.role_already_assigned` |
| `role_in_use` | 409 | Deleting a role assigned to users | `errors.codes.role_in_use` |
| `system_role_protected` | 409 | Changing or deleting a system role | `errors.codes.system_role_protected` |
| `admin_role_locked` | 409 | Changing the permissions of the Admin role | `errors.codes.admin_role_locked` |
| `admin_role_restricted` | 403, 409 | Assigning or removing the Admin role in a way that is not allowed (409); creating an account with the Admin role without being an Admin (403) | `errors.codes.admin_role_restricted` |
| `would_lock_out` | 409 | The permission change would leave nobody able to manage roles | `errors.codes.would_lock_out` |
| `unknown_permission` | 400 | Permission outside the catalog | `errors.codes.unknown_permission` |
| `invalid_max_grant_hours` | 400 | Maximum temporary access duration out of range | — |
| `role_not_requestable` | 400, 409 | Role that does not accept access requests | `errors.codes.role_not_requestable` |
| `request_already_open` | 409 | There is already an open request for the same role | `errors.codes.request_already_open` |
| `too_many_pending` | 409 | Limit of pending requests reached | `errors.codes.too_many_pending` |
| `request_not_pending` | 409 | Approving, denying or revoking a request that is not in the expected state | `errors.codes.request_not_pending` |
| `self_review` | 409 | Reviewing your own access request | `errors.codes.self_review` |
| `access_request_not_found` | 404 | Unknown access request | `errors.notFound` |
| `invalid_grant_hours` | 400 | Requested or granted duration out of range | — |
| `invalid_reason_length` | 400 | Length of the request's justification out of range | — |
| `invalid_note_length` | 400 | Length of the denial note out of range | — |
| `invalid_page` | 400 | Page or page size out of range | — |
| `simulation_too_broad` | 400 | Simulation with too many changes | `errors.codes.simulation_too_broad` |
| `invalid_simulation_changes` | 400 | Simulation with no changes or more than allowed | — |
| `unknown_change_type` | 400 | Unknown change type in the simulation | — |
| `invalid_explain_request` | 400 | Incomplete request to explain an access | — |
| `ai_disabled` | 503 | AI assistant not configured | `errors.codes.ai_disabled` |
| `ai_unavailable` | 502 | The AI provider did not answer or answered with an error | `errors.codes.ai_unavailable` |
| `api_key_limit_reached` | 409 | The user's limit of active API keys | `errors.codes.api_key_limit_reached` |
| `api_key_name_in_use` | 409 | API key name already in use | `errors.codes.api_key_name_in_use` |
| `api_key_read_only` | 403 | Read-only API key on a write route | `errors.codes.api_key_read_only` |
| `api_key_not_found` | 404 | API key that does not exist or belongs to another user | `errors.notFound` |
| `invalid_api_key_name` | 400 | Empty or too long API key name | — |
| `invalid_api_key_expiration` | 400 | API key expiration out of range | — |
| `invalid_api_key_scope` | 400 | Unknown API key scope | — |
| `avatar_too_large` | 400 | Profile picture above the size limit | `errors.codes.avatar_too_large` |
| `avatar_invalid_type` | 400 | File that is not an accepted image | `errors.codes.avatar_invalid_type` |
| `avatar_empty` | 400 | Picture upload without a file | `errors.codes.avatar_empty` |
| `avatar_not_found` | 404 | User without a profile picture | `errors.notFound` |
| `avatar_storage_unavailable` | 503 | The picture could not be saved | `errors.generic` |
| `oidc_invalid_request` | 400 | Invalid OIDC authorization request | `errors.codes.oidc_invalid_request` |
| `oidc_client_not_found` | 404 | Unknown OIDC app | `errors.codes.oidc_client_not_found` |
| `oidc_authorization_not_found` | 404 | OIDC authorization that does not exist or belongs to another user | `errors.notFound` |
| `client_id_in_use` | 409 | OIDC app `client_id` already in use | `errors.codes.client_id_in_use` |
| `invalid_redirect_uri` | 400 | Redirect URI refused | `errors.codes.invalid_redirect_uri` |
| `invalid_scope` | 400 | OIDC scope unknown or not allowed | `errors.codes.invalid_scope` |
| `invalid_display_name` | 400 | Empty or too long OIDC app display name | — |
| `public_client_without_secret` | 400 | Rotating the secret of a public OIDC app | — |
| `invalid_dashboard_period` | 400 | Dashboard period outside the accepted values | — |
| `audit_unavailable` | 503 | The audit entry was not written; the critical operation was undone | `errors.auditUnavailable` |
| `backup_disabled` | 409 | Backup is off in the configuration | — |
| `backup_in_progress` | 409 | A backup is already running | — |
| `backup_failed` | 503 | The backup did not finish | — |

## Codes by status

When the error response has no `code` of its own, the code comes from the status:

| Status | Code |
|---|---|
| `401` | `authentication_required` |
| `403` | `permission_denied` |
| `404` | `not_found` |
| `405` | `method_not_allowed` |
| `413` | `request_too_large` |
| `415` | `unsupported_media_type` |
| `429` | `rate_limited` |
| `5xx` | `internal_error` |
| any other `4xx` | `invalid_request` |

## Errors generated by the compose proxy

In [Docker](deployment.md#docker), nginx sits in front of the API and answers by itself when the request does not reach it. These errors have the same format, with `status`, `title`, `detail` and `code`, but **without** `correlationId`: the API never saw them. Errors returned by the API itself pass through nginx unchanged.

| Status | Code | When it happens | Screen |
|---|---|---|---|
| `413` | `request_too_large` | Body above 2 MB plus 64 KB, the same limit as the avatar upload | `errors.codes.request_too_large` |
| `502`, `503`, `504` | `upstream_unavailable` | The API is stopped, restarting or did not answer in time | `errors.codes.upstream_unavailable` |

`request_too_large` is the same code the API uses for `413`. `upstream_unavailable` exists only in the proxy and stays out of `ErrorCodes`. Neither ends the session in the client.

## Outside this contract

- The OpenID Connect protocol endpoints (`/connect/*`, `/.well-known/*`) answer in OpenIddict's OAuth 2.0 format (`error`, `error_description`), as the specification requires.
- The health endpoints (`/health/*`) answer in the health check's own format.
