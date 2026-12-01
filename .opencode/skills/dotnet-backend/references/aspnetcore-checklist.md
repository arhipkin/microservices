# ASP.NET Core review checklist

- Middleware order is intentional (forwarded headers, routing, authentication, authorization, endpoints).
- Authentication is not confused with authorization.
- CORS is narrowly configured and is not treated as an authentication control.
- Secrets are supplied through a secret manager/environment at runtime.
- Outbound HTTP uses typed/named clients and timeouts.
- Health endpoints do not expose sensitive diagnostics publicly.
- Exceptions are mapped consistently and logs retain correlation identifiers.
