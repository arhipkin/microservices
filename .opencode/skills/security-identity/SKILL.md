---
name: security-identity
description: Design and implement authentication, authorization, user-account security, OAuth 2.0, OpenID Connect, ASP.NET Core Identity, and OpenIddict. Use for token, claims, scopes, MFA, client, and identity security decisions.
---

# Skill: Security, Identity and OpenIddict

## Mission
Implement standards-based authentication and authorization for the Identity Platform. Security-sensitive changes require explicit threat analysis and tests.

## Architecture
- ASP.NET Core Identity manages user accounts, credentials and related account workflows.
- OpenIddict provides OAuth 2.0 / OpenID Connect protocol server functionality.
- OAuth/OIDC protocol endpoints belong to the Identity Provider, not to the YARP Gateway.
- Gateway may validate tokens and enforce coarse routing/access rules, but downstream services must enforce their own authorization for protected operations.
- Do not treat possession of a valid JWT as proof that a user may perform every action.

## Protocol baseline
- Prefer Authorization Code flow with PKCE for interactive clients.
- Use exact redirect URI matching and strict client registration.
- Validate issuer, audience, signature, lifetime, scopes and required claims.
- Use HTTPS outside local development.
- Define access-token lifetime, refresh-token rotation/reuse detection policy and revocation behavior.
- Do not use implicit flow or resource-owner-password credentials for new designs.
- Separate ID tokens from access tokens; do not send ID tokens to APIs as bearer access tokens.
- Request minimum scopes and claims.
- Use asymmetric signing keys and a managed rotation process where appropriate.

## Authorization
- Authentication answers who the caller is; authorization answers what the caller may do.
- Prefer policies/permissions tied to business capabilities.
- Enforce resource ownership and tenant boundaries in the service handling the resource.
- Never trust user-supplied role, tenant or subject identifiers without validation.
- Avoid broad wildcard scopes.

## Credential and secret handling
- Store password hashes using supported ASP.NET Core Identity mechanisms; never implement password hashing yourself.
- Never log passwords, authorization codes, access/refresh tokens, client secrets or private keys.
- Keep signing/encryption keys and client secrets in a secret store or protected deployment mechanism.
- Plan key rotation, backup, access control and incident response.
- Rate-limit sensitive endpoints and add abuse controls for login, recovery and registration.

## OpenIddict implementation
Use the OpenIddict documentation for exact server/client/validation configuration and version-specific APIs. Configure endpoints, permissions, scopes, grant types, PKCE requirements and token formats explicitly. Keep protocol configuration out of domain entities.
Do not invent configuration defaults; inspect the actual package version and current code.

## Testing
- Valid/invalid credentials.
- PKCE required and enforced.
- Exact redirect URI checks.
- Wrong issuer/audience/signature/expiry.
- Missing scope and insufficient permission.
- Refresh-token rotation/reuse and revocation.
- Logout/session behavior.
- CORS/CSRF behavior for browser clients.
- Key rotation and startup failure on missing production keys.

## Review output
Classify findings by exploitability and impact. Never claim the system is secure merely because JWT validation middleware is present.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [OAuth 2.0 / OpenID Connect checklist](references/oauth-oidc-checklist.md)
