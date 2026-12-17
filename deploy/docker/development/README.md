# Local development infrastructure

## Start

```bash
cp .env.example .env
# Edit .env and replace all example passwords.
docker compose config
docker compose up -d --build
```

The first `up` builds a small Redpanda image containing config files owned by the image's non-root `redpanda` user, then generates a local CA and a broker TLS certificate in `.local/redpanda-certs/`. This avoids a startup `chown` failure caused by bind-mounting host-owned config files into `/etc/redpanda`.
The CA certificate for WSL/.NET Kafka clients is:

```text
.local/redpanda-certs/ca.crt
```

## Local endpoints

| Service | Address | Credentials / notes |
|---|---|---|
| PostgreSQL | `localhost:5432` | `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` from `.env` |
| Redis | `localhost:6379` | ACL user `default`, password `REDIS_PASSWORD` |
| Redpanda Kafka | `localhost:19092` | `SASL_SSL`, `SCRAM-SHA-256`, CA file above |
| Redpanda Console | <http://localhost:8181> | HTTP only; its broker/Admin API credentials come from `.env` |
| RedisInsight | <http://localhost:5540> | HTTP only; connect to host `redis`, port `6379`, user `default` |

For .NET Kafka clients running in WSL, set:

- `bootstrap.servers=localhost:19092`
- `security.protocol=SASL_SSL`
- `sasl.mechanism=SCRAM-SHA-256`
- `sasl.username` / `sasl.password` from `.env`
- `ssl.ca.location=<absolute path to>/.local/redpanda-certs/ca.crt`

For .NET applications running as Compose services, use `redpanda:9092` as the bootstrap server and mount the CA file into the application container. Use `postgres:5432` and `redis:6379` for the other dependencies.

## Useful commands

```bash
docker compose ps
docker compose logs -f postgres redis redpanda redpanda-console redisinsight
docker compose down
```

`docker compose down` preserves named volumes. To delete all local database data, including PostgreSQL, Redis and Redpanda, run:

```bash
docker compose down -v
```

To regenerate the local Redpanda CA/certificate, stop the stack, remove `.local/redpanda-certs/`, then run `docker compose up -d` again. The Redpanda data volume is not removed by this operation.

## Notes

- This is a single-node local development setup, not a production Redpanda/PostgreSQL/Redis deployment. Redpanda's current Docker quickstart recommends at least 4 GiB of free RAM before starting the stack; the configured container memory ceilings sum to about 3.6 GiB, and Docker/WSL need additional headroom.
- Redpanda runs in `dev-container` mode. Its development defaults relax durability (including bypassing `fsync`), so the named volume preserves state across ordinary container restarts, but this is not a durability guarantee against abrupt host/container failure.
- Kafka client traffic is encrypted with TLS and authenticated with SCRAM-SHA-256. Client certificates are not required (server-authenticated TLS, not mTLS).
- Redpanda Admin API uses HTTP Basic Auth but is not TLS-encrypted; it is not published to the host and is reachable only from the private Compose network. Redpanda Console and RedisInsight web UIs use HTTP and are bound to `127.0.0.1` only.
- The Redis memory budget is set to 128 MiB, with `allkeys-lru` eviction. Change the policy to `noeviction` if Redis is used as a correctness-critical datastore rather than a cache.
- Resource limits are per-container upper bounds. The sum of configured memory limits is approximately 3.6 GiB; actual idle usage should be lower.
