---
name: infrastructure
description: Design and review .NET service infrastructure and deployment concerns, including containerization, configuration, secrets, health checks, environments, rollout, and operational readiness.
---

# Skill: Infrastructure and Deployment

## Mission
Make local development reproducible and production deployment explicit, secure and diagnosable.

## Docker
- Use multi-stage builds and non-root runtime users where practical.
- Pin base image tags/digests according to update policy.
- Keep build context small; use `.dockerignore`.
- Do not copy secrets into images or layers.
- Configure graceful shutdown and correct signal handling.
- Separate build-time and runtime configuration.

## Docker Compose
For local development, define health checks and dependency readiness. `depends_on` alone does not guarantee that a dependency is ready unless health conditions are configured and supported. Persist data only where required. Keep local credentials clearly marked as development-only.

## Configuration
- Use environment-specific configuration overlays only for non-secret settings.
- Inject secrets at runtime via environment/secret store.
- Validate mandatory options at startup.
- Avoid one configuration file containing production credentials.
- Document required ports, volumes, health endpoints and startup order.

## Database deployment
- PostgreSQL is the database in every environment. Provision a dedicated test database with readiness checks for local runs and CI.
- In production, use managed/operated PostgreSQL with backups, restore drills, monitoring and least-privilege accounts.
- Apply migrations through a controlled release/migration job, not concurrently from every replica.
- Define backup, restore, retention and disaster-recovery objectives.

## Kafka deployment
Document broker endpoints, TLS/SASL, ACLs, topic provisioning, partitions, retention, replication factor and monitoring. Local single-node Kafka is for development only; production availability requires a suitable cluster topology.

## Redis
Use only where needed. Define eviction, TTL, persistence and failure behavior. Cache is not the source of truth unless the system explicitly designs it as such.

## ELK deployment and operations

- Define Elasticsearch topology/storage, cluster health, snapshots/backups, retention and lifecycle policies.
- Configure Logstash pipelines or Elastic Agent/Beats ingestion with bounded buffering and backpressure behavior.
- Use TLS and authentication between shippers, Logstash and Elasticsearch; grant least-privilege roles.
- Provision index templates/data streams and mappings for structured application fields, including `correlation.id`, `trace.id` and service/environment metadata.
- Restrict Kibana access by role and environment; avoid exposing operational logs publicly.
- Monitor ingestion lag, dropped events, pipeline errors, Elasticsearch disk pressure and cluster health.
- Treat logs as potentially sensitive data; define redaction, retention and deletion policies.

## Operational readiness
Health/readiness, resource requests/limits, secrets, certificates, log retention, metrics, alerts, backups, migration plan, rollback plan and runbooks must be considered before production.


## Supporting reference files
Read the relevant supporting document when the task touches that topic. These files are not loaded automatically.
- [Deployment checklist](references/deployment-checklist.md)
