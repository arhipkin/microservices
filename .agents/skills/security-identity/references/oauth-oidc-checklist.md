# OAuth 2.0 / OpenID Connect checklist

- Correct issuer and discovery metadata.
- Authorization Code + PKCE for public interactive clients.
- Redirect URI exact matching.
- Client type and authentication method correctly modeled.
- Scopes and resources/audiences explicitly defined.
- ID token and access token used for their intended purposes.
- Token validation includes signature, issuer, audience and lifetime.
- Refresh-token rotation/reuse policy defined.
- Logout, revocation and key rotation considered.
- HTTPS and secure cookies configured for deployed environments.
- Sensitive protocol values excluded from logs.
