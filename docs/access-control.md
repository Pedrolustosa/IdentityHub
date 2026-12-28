# Access control

[← Back to the README](../README.md)

Users, roles, permissions, the access simulator and temporary access.

- [User management](#user-management)
  - [Creating accounts and resetting 2FA](#creating-accounts-and-resetting-2fa)
- [Roles and permissions](#roles-and-permissions)
- [Access simulator](#access-simulator)
- [Temporary access (just-in-time)](#temporary-access-just-in-time)

## User management

The **Users** page lists every account with its photo, name, email, phone, roles and status. It can be searched by name or email and filtered by role and status, page by page. Viewing it requires `users.read`; changing anything requires `users.manage`.

- **Activate / Deactivate**: a deactivated user cannot sign in, and all of their sessions [end immediately](authentication.md#session-revocation), including access tokens already issued. API keys of a deactivated user stop working too.
- **Manage roles**: assign or remove roles, including custom ones. The change applies from the user's next request on, without signing in again.
- **Create user**: creates an account with a temporary password that must be changed at the first sign-in, even with public registration closed ([details](administration.md#creating-accounts-with-registration-closed)).
- **Reset 2FA**: shown for accounts with 2FA on, never for your own; turns 2FA off and ends every session and API key of that user ([details](administration.md#resetting-another-users-2fa)).

Safety rules:

| Rule | Error code |
|---|---|
| You cannot deactivate your own account | `self_deactivation` |
| You cannot remove your own `Admin` role | `self_role_removal` |
| The last active admin cannot be deactivated or lose the `Admin` role | `last_admin` |
| Only admins can assign or remove the `Admin` role | `admin_role_restricted` |

Every change, including blocked attempts, is recorded in the [audit log](administration.md#audit-log).

| Endpoint | Purpose |
|---|---|
| `GET /api/users` | Paged list. Query parameters: `search`, `role` (any existing role name, case-insensitive; unknown names return `400` with `invalid_role`), `isActive`, `page` (1–100000), `pageSize` (1–50) |
| `POST /api/users` | Creates an account with a temporary password (`fullName`, `email`, `phoneNumber`, `password`, `roles`); answers `201` with the list item |
| `DELETE /api/users/{id}/two-factor` | Resets the 2FA of another user (`{ "password": "<your password>" }`); answers `204` |
| `PATCH /api/users/{id}/status` | Activates or deactivates a user (`{ "isActive": false }`) |
| `POST /api/users/{id}/roles` | Assigns a role (`{ "role": "..." }`) |
| `DELETE /api/users/{id}/roles/{role}` | Removes a role |

These routes are JWT only. The signed-in user's own data is under `/api/users/me` (`GET` to read, `PUT` to edit the profile). Password changes use `POST /api/auth/change-password` only.

### Creating accounts and resetting 2FA

Both actions use the existing `users.manage` permission; there is no separate permission. The rules are the ones already used for roles and user status:

| Actor | Target | Create an account with the role | Reset the 2FA of the target |
|---|---|---|---|
| Admin | Any | Allowed, including `Admin` | Allowed (not on your own account: `409 cannot_reset_own_two_factor`) |
| `users.manage`, not Admin | Role `Admin` | `403 admin_role_restricted` | `403 admin_account_restricted` (`AdminAccountProtected`) |
| `users.manage`, not Admin | Role with a permission the actor does not hold permanently | `403 privilege_escalation` (`PrivilegeEscalationBlocked`, details = role) | `403 privilege_escalation` (`PrivilegeEscalationBlocked`, `user.reset_two_factor`) |
| `users.manage`, not Admin | Roles whose permissions the actor holds permanently | Allowed | Allowed |
| Without `users.manage` | Any | `403 permission_denied` | `403 permission_denied` |

Each role in the list is checked on its own, before anything is written; one refused role refuses the whole request, so an account is never created with part of its roles. The 2FA reset also asks for the actor's own password, checked with the [sign-in block](authentication.md#sign-in-blocking) of the actor's account.

## Roles and permissions

Access to admin areas is decided by **permissions** (`resource.action`), not by role names. A role grants a set of permissions, and a user has a permission when any of their roles grants it. API keys inherit the permissions of their owner's roles.

- The `Admin` role always has every permission, including ones added in future versions. Its permissions cannot be edited, and it cannot be renamed or deleted.
- `Admin` and `User` are system roles. `User` has no permissions by default.
- To create a custom role, open **Roles**, choose **New role**, give it a name and an optional description, then select its permissions and save. Assign it to users from **Users** > **Manage roles**.
- Custom roles cannot be deleted while they are assigned to users, and a change that would remove your own `roles.manage` is rejected.

**Public roles.** The roles in `Registration:SelfAssignableRoles` (`User` when the list is empty) are given to anyone who signs up, so they are public. Only an Admin can change their permissions, rename them, make them requestable, delete them, or create or rename a role to one of those names. Anyone else gets `403 public_role_restricted` and the audit log records `PublicRoleProtected` with the role name and the operation (`role.set_permissions`, `role.rename`, `role.make_requestable`, `role.delete`, `role.create`). The **Roles** page shows a note on a public role and, for non-admins, locks its permissions. On startup the API logs `PUBLIC_ROLE_HAS_PERMISSIONS role=<name> permissions=<count>` once for each public role that grants any permission; the API still starts.

**Only manage what you hold permanently.** A non-admin can only act on access they hold through their **permanent** roles (temporary grants do not count). Otherwise the API answers `403 privilege_escalation` and records `PrivilegeEscalationBlocked` with the operation and the missing permissions:

| Operation | Rule | `operation` in the audit |
|---|---|---|
| Grant a permission to a role | Hold the permission | `role.grant_permissions` (details list the permissions) |
| Remove a permission from a role | Hold the permission | `role.remove_permissions` |
| Make a role requestable | Hold every permission of the role | `role.make_requestable` |
| Delete a role | Hold every permission of the role | `role.delete` |
| Activate or deactivate a user | Hold every permanent permission of the user | `user.set_status` |
| Reset the 2FA of a user | Hold every permanent permission of the user | `user.reset_two_factor` |
| Create a user with roles | Hold every permission of each role | details list the role |
| Remove a role from a user | Hold every permission of the role | `user.remove_role` |
| Assign a role to a user | Hold every permission of the role (unchanged) | details list the permissions |
| Approve a temporary access request | Hold every permission of the role | `access_request.approve` |

Admins are exempt, and the last-admin rules still apply.

Permission catalog:

| Permission | Grants |
|---|---|
| `users.read` | List and search users |
| `users.manage` | Create accounts, activate, deactivate, change user roles and reset another user's 2FA |
| `roles.read` | View roles and the permission catalog |
| `roles.manage` | Create, edit and delete roles and change their permissions |
| `audit.read` | View the audit log |
| `audit.verify` | Run an integrity check of the audit log |
| `dashboard.read` | View the admin dashboard |
| `assistant.use` | Use the AI assistant |
| `oidc.clients.read` | View the registered OpenID Connect client apps |
| `oidc.clients.manage` | Register, edit and delete OpenID Connect client apps and rotate their secrets |
| `access.simulate` | Use the access simulator |
| `access.review` | Review temporary access requests: approve, deny and revoke |

The catalog lives in code; the database only stores which permissions each custom role has. Permissions are not stored in the JWT: the server checks them on every request, from the roles in the token, with a 5-minute cache that is invalidated immediately when a role's permissions change or a role is renamed or deleted.

Endpoints (JWT only): `GET /api/permissions`, `GET/POST /api/roles`, `PUT /api/roles/{id}`, `PUT /api/roles/{id}/permissions` and `DELETE /api/roles/{id}`. `GET /api/users/me/permissions` returns the signed-in user's effective permissions.

## Access simulator

The **Access simulator** page (permission `access.simulate`; Admins have it implicitly) answers access questions **without changing anything**. Every route under `/api/access` is read-only and JWT-only (API keys are rejected): nothing is saved, no token is issued and no role or permission changes. To make a change for real, use the **Users** and **Roles** pages.

- **User access**: pick a user to see their roles and effective permissions, grouped by resource, with the roles each one comes from (`Implicit` for Admin). "Why this permission?" shows the decision step by step for each role and, when denied, the roles that would grant it. Deactivated users have no effective access.
- **Who has this permission**: pick a permission to list, page by page, the users that hold it and through which roles, including deactivated users (marked as such).
- **Simulate changes**: build a scenario of up to 20 changes (assign or remove a role, grant or revoke a permission on a role, delete a role, deactivate a user) and see who gains or loses access, before and after. Changes are applied in order and validated with the same rules and error codes as the real operations; a rejected change is left out and the others continue. Scenarios affecting more than 500 users are refused (`simulation_too_broad`).

Detected risks:

| Code | Severity | When |
|---|---|---|
| `last_admin_removed` | critical | No active Admin user would be left |
| `author_would_lose_roles_manage` | critical | You would lose `roles.manage` yourself |
| `user_left_without_roles` | warning | A user would be left without any role |
| `sensitive_permission_gained` | warning | A user would gain `users.manage`, `roles.manage` or `oidc.clients.manage` |
| `bulk_access_loss` | warning | More than 10 users would lose a permission |
| `change_rejected` | info | Some changes were rejected (the codes are listed) |

When the AI assistant is configured (`Ai:Provider` other than `Disabled`), an **Explain with AI** button summarizes a check or a simulation in plain text. The server recomputes the result itself and sends the model only roles, permissions, decisions, risks and anonymous labels (`user_1`, `user_2`, …), never names, emails, ids or credentials; the labels are mapped back to names locally. It is limited to 10 requests per minute per user.

| Endpoint | Purpose |
|---|---|
| `GET /api/access/users/{userId}/effective` | Effective access of a user |
| `POST /api/access/check` | Explains why a user has or lacks a permission |
| `GET /api/access/permissions/{permission}/holders?page=1&pageSize=20` | Users that hold a permission through permanent roles or active temporary grants; each item lists `sources` (`Role` or `Temporary` with role name, request id and UTC expiry) |
| `POST /api/access/simulate` | Simulates a scenario of changes |
| `POST /api/access/explain` | Plain-text explanation with AI |

## Temporary access (just-in-time)

Users do not need to carry high privileges all the time. On the **Access** page a user requests a role for a few hours with a reason (10 to 500 characters). A reviewer decides on the **Approvals** page, and the access ends by itself when the time is up.

- **Request**: only roles marked as requestable are offered, up to the role's maximum hours. A user cannot request a role they already have, cannot have two open requests or grants for the same role, and can have at most 3 pending requests. Pending requests can be cancelled by their owner and expire after 72 hours without a decision.
- **Review** (permission `access.review`; Admins have it implicitly): the Pending, Active and History tabs show the requester, the role and its permissions, the hours requested, the reason and how long it has been waiting. The reviewer can approve the same or fewer hours, deny with a note (3 to 500 characters) or revoke an active grant. The sidebar shows how many requests are pending.
- **Four eyes and no escalation**: nobody can review their own request (`self_review`), and a reviewer who is not Admin must hold every permission of the role **permanently** to approve it (`403 privilege_escalation`): a permission held only through another temporary grant does not count. The same “only grant what you hold” rule applies to permanent role and permission changes (`privilege_escalation`); temporary JIT grants do not count toward permanent grants. Admin accounts can only be changed by an Admin (`admin_account_restricted`). Two reviewers deciding at the same time cannot both succeed.
- **Immediate effect**: the grant is never added to the user's roles, to the JWT or to the OIDC `role` claim. Effective permissions are the permanent roles plus the roles of active grants, checked against the server clock on every request, so access starts on approval and stops at the exact expiry or on revoke without signing in again. A background job marks finished grants and stale requests as expired, and asking for the same role again does it right away, but security never depends on it. The navbar shows a countdown for each active grant, and the access simulator lists active grants as temporary sources with their expiry.
- **Requestable roles**: on the **Roles** page, edit a role and check "Can be requested temporarily" with a maximum of 1 to 72 hours. Admin is never requestable unless `AccessRequests:AllowAdminRole` is `true`; in that case only these two fields of Admin can be changed.
- **Audit**: requests, approvals, denials, cancellations, revocations and expirations are recorded with the role and the hours, never with the reason. The dashboard shows pending requests and active temporary access.

| Setting (`AccessRequests`) | Default | Meaning |
|---|---|---|
| `MaxPendingPerUser` | `3` | Pending requests a user can have at the same time |
| `PendingExpirationHours` | `72` | Hours before an undecided request expires |
| `SweepIntervalSeconds` | `60` | How often the background job tidies up statuses |
| `AllowAdminRole` | `false` | Allows Admin to be marked as requestable |

| Endpoint | Purpose |
|---|---|
| `GET /api/access-requests/requestable-roles` | Roles the user can request |
| `POST /api/access-requests` | Requests a role for some hours |
| `GET /api/access-requests/mine` | The user's own requests |
| `POST /api/access-requests/{id}/cancel` | Cancels an own pending request |
| `GET /api/access-requests?status=&search=&roleId=&page=1&pageSize=10` | Lists requests for reviewers |
| `GET /api/access-requests/pending-count` | Number of pending requests |
| `POST /api/access-requests/{id}/approve` | Approves with the granted hours and an optional note |
| `POST /api/access-requests/{id}/deny` | Denies with a note |
| `POST /api/access-requests/{id}/revoke` | Ends an active grant |

All routes are JWT-only (API keys are rejected), and the POSTs are limited to 10 requests per minute per user. `GET /api/users/me/permissions` also returns `temporaryGrants` with each active role and its expiry.
